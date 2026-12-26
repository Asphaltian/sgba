using System.IO;

namespace Emulotl.Gb;

public sealed class Gb : IEmulatorCore
{
	public const int ClockRate = 0x400000;
	public const int FrameLength = 70224;

	private const int FrameCycles = FrameLength * 2;
	private const int MaxFrameShift = FrameCycles / 200;
	private const int PictureLead = 912;
	private const int StepBudget = 4096;
	private const int DataBusDecay = 12;
	private const int StateCapacity = 256 * 1024;

	public SystemProfile Profile { get; }
	public Sm83 Cpu { get; }
	public GbMemory Memory { get; }
	public GbDma Dma { get; }
	public GbVideo Video { get; }
	public GbAudio Audio { get; }
	public GbTimer Timer { get; }
	public GbJoypad Joypad { get; }
	public GbSerial Serial { get; }
	public GbInfrared Infrared { get; }
	public GbCheats Cheats { get; }
	public Cartridge Cartridge { get; private set; }
	public GbCable Cable { get; set; }
	public object RunLock { get; set; } = new();

	public byte[] Io { get; } = new byte[0x80];
	public bool IsColor { get; private set; }
	public bool IsColorMode;
	public bool IsDoubleSpeed;
	public bool HasBooted;
	public byte InterruptEnable;
	public byte DataBus;
	public int SpeedSwitchHalt;

	private readonly IVideoOutput[] _screens;
	private Savestate _state;
	private int _dataBusDecay;
	private int _speedSwitchCountdown;
	private int _speedSwitchFreeze;
	private ulong _seed;
	private int _frameCycles;
	private int _frameEnd = FrameCycles;
	private int _pictureCycles = FrameCycles - PictureLead;

	public Gb( SystemProfile profile )
	{
		Profile = profile;
		Cpu = new Sm83( this );
		Memory = new GbMemory( this );
		Dma = new GbDma( this );
		Video = new GbVideo( this );
		Audio = new GbAudio( this );
		Timer = new GbTimer( this );
		Joypad = new GbJoypad( this );
		Serial = new GbSerial( this );
		Infrared = new GbInfrared( this );
		Cheats = new GbCheats( this );
		_screens = [Video.Screen];
	}

	public bool IsInFrame { get; private set; }
	public bool IsFrameDone => _frameCycles >= _frameEnd;
	public Vector2 Rumble => new( Cartridge?.Rumble ?? 0 );

	IReadOnlyList<IVideoOutput> IEmulatorCore.Screens => _screens;
	IAudioOutput IEmulatorCore.Audio => Audio;
	ISaveData IEmulatorCore.SaveData => Cartridge;
	ICheatDevice IEmulatorCore.Cheats => Cheats;
	IMemoryBus IEmulatorCore.Memory => Memory;

	public void LoadRom( byte[] romData )
	{
		Cartridge = Cartridge.Create( this, romData );
		IsColor = GbSystem.IsColorGame( romData );
	}

	public void Reset()
	{
		_seed = 0;
		Array.Clear( Io );
		InterruptEnable = 0;
		DataBus = 0;
		HasBooted = IsDoubleSpeed = false;
		IsColorMode = IsColor;
		SpeedSwitchHalt = _speedSwitchCountdown = _speedSwitchFreeze = _dataBusDecay = 0;
		Cpu.Reset();
		Cartridge.Reset();
		Memory.Reset();
		Dma.Reset();
		Video.Reset();
		Audio.Reset();
		Joypad.Reset();
		Serial.Reset();
		Infrared.Reset();
		Timer.Reset();
	}

	public void RunFrame()
	{
		while ( !StepFrame() ) ;
	}

	public bool StepFrame()
	{
		lock ( RunLock )
			return RunPartOfFrame();
	}

	public int Step()
	{
		int start = _frameCycles;
		Cpu.Step();
		return _frameCycles - start;
	}

	public void FinishPicture()
	{
		_pictureCycles = _frameCycles;
		Cartridge.FinishPicture();
	}

	public void SetButtons( int player, ulong pressedMask ) => Joypad.SetButtons( (byte)pressedMask );

	public void SetMotion( MotionState motion ) => Cartridge.SetMotion( motion );

	public void SaveState( Stream target, byte[] screenshot )
	{
		using BinaryWriter writer = new( target, System.Text.Encoding.UTF8, true );
		SuspendPoint.WriteHeader( writer, GbSystem.StateMagic, screenshot, GbVideo.Width * GbVideo.Height * 4 );
		_state ??= new Savestate( StateCapacity );
		_state.Begin();
		lock ( RunLock )
			DoSavestate( _state );
		writer.Write( _state.Finish() );
	}

	public void LoadState( byte[] data )
	{
		int start = SuspendPoint.ReadHeader( data, GbSystem.StateMagic, GbVideo.Width * GbVideo.Height * 4 );
		Savestate file = new( data.AsSpan( start ).ToArray() );
		lock ( RunLock )
			DoSavestate( file );
	}

	public void Advance( int cycles )
	{
		if ( _speedSwitchCountdown != 0 )
			cycles = CountDownSpeedSwitch( cycles );

		Dma.PendingCycles = cycles;
		Timer.Run( cycles );
		Cartridge.RunClocked( cycles );

		if ( SpeedSwitchHalt != 0 )
		{
			SpeedSwitchHalt = Math.Max( SpeedSwitchHalt - cycles, 0 );
			if ( SpeedSwitchHalt == 0 )
				Cpu.IsHalted = false;
		}

		if ( _speedSwitchFreeze != 0 )
		{
			int frozen = Math.Min( _speedSwitchFreeze, cycles );
			_speedSwitchFreeze -= frozen;
			cycles -= frozen;
			if ( cycles == 0 )
				return;
		}

		if ( !IsDoubleSpeed )
			cycles <<= 1;

		_frameCycles += cycles;
		DecayDataBus( cycles );
		Joypad.Run( cycles );
		Audio.Run( false );
		Video.Run( cycles );
		if ( !Cpu.IsStopped )
			Dma.Run();
		Infrared.Run( cycles );
		Cartridge.Run( cycles );
	}

	public void SwitchSpeed( int haltLength )
	{
		if ( IsDoubleSpeed )
		{
			if ( (Io[Register.LCDC] & Lcdc.Enable) != 0 && Video.IsMisaligned )
				_speedSwitchFreeze = 2;
			IsDoubleSpeed = false;
		}
		else
		{
			_speedSwitchCountdown = 6;
			_speedSwitchFreeze = 1;
		}

		if ( haltLength != 0 )
		{
			SpeedSwitchHalt = haltLength;
			_speedSwitchFreeze = 5;
		}

		Io[Register.KEY1] = 0;
	}

	public void DriveDataBus( byte value )
	{
		DataBus = value;
		_dataBusDecay = DataBusDecay;
	}

	public byte NextRandom()
	{
		_seed = _seed * 0x27BB2EE687B0B0FD + 0xB504F32D;
		return (byte)(_seed >> 56);
	}

	private bool RunPartOfFrame()
	{
		if ( !IsInFrame )
		{
			Audio.BeginFrame();
			IsInFrame = true;
		}

		if ( Cable != null )
			Cable.Run( this );
		else
			RunSteps();

		if ( !IsFrameDone )
			return false;

		IsInFrame = false;
		AlignNextFrame();
		return true;
	}

	private void RunSteps()
	{
		for ( int i = 0; i < StepBudget && !IsFrameDone; i++ )
			Step();
	}

	private void AlignNextFrame()
	{
		int late = _frameEnd - PictureLead - _pictureCycles;
		if ( late > FrameCycles / 2 )
			late -= FrameCycles;

		_frameCycles -= _frameEnd;
		_frameEnd = FrameCycles - Math.Clamp( late, -MaxFrameShift, MaxFrameShift );
		_pictureCycles = _frameEnd - PictureLead;
	}

	private int CountDownSpeedSwitch( int cycles )
	{
		if ( _speedSwitchCountdown > cycles )
		{
			_speedSwitchCountdown -= cycles;
			return cycles;
		}

		int left = _speedSwitchCountdown;
		_speedSwitchCountdown = 0;
		if ( left < cycles )
		{
			Advance( left );
			cycles -= left;
		}

		IsDoubleSpeed = !IsDoubleSpeed;
		return cycles;
	}

	private void DecayDataBus( int cycles )
	{
		if ( _dataBusDecay == 0 )
			return;

		_dataBusDecay = Math.Max( _dataBusDecay - cycles, 0 );
		if ( _dataBusDecay == 0 )
			DataBus = 0xFF;
	}

	private void DoSavestate( Savestate file )
	{
		file.Section( "GMBY" );
		file.VarArray( Io );
		file.Var( ref IsColorMode );
		file.Var( ref IsDoubleSpeed );
		file.Var( ref HasBooted );
		file.Var( ref InterruptEnable );
		file.Var( ref DataBus );
		file.Var( ref _dataBusDecay );
		file.Var( ref SpeedSwitchHalt );
		file.Var( ref _speedSwitchCountdown );
		file.Var( ref _speedSwitchFreeze );
		file.Var( ref _seed );
		Cpu.DoSavestate( file );
		Memory.DoSavestate( file );
		Dma.DoSavestate( file );
		Video.DoSavestate( file );
		Audio.DoSavestate( file );
		Timer.DoSavestate( file );
		Joypad.DoSavestate( file );
		Serial.DoSavestate( file );
		Infrared.DoSavestate( file );
		Cartridge.DoSavestate( file );
	}
}
