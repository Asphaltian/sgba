using System.IO;

namespace Emulotl.Gba;

public class Gba : IEmulatorCore
{
	public GbaTiming Timing { get; }
	public ArmCore Cpu { get; private set; }
	public GbaMemory Memory { get; private set; }
	public GbaVideo Video { get; private set; }
	public GbaIo Io { get; private set; }
	public GbaDmaController Dma { get; private set; }
	public GbaTimerController Timers { get; private set; }
	public GbaBios Bios { get; private set; }
	public GbaAudio Audio { get; private set; }
	public GbaSavedata Savedata { get; private set; }
	public GbaCartridgeHardware Hardware { get; private set; }
	public GbaCheats Cheats { get; private set; }

	public bool IsRunning { get; set; }
	public int CyclesThisFrame { get; set; }
	public long FrameCounter { get; set; }
	public long TotalCycles { get; set; }
	public ushort KeysActive { get; set; }
	public ushort KeysLast { get; set; } = 0x400;
	public bool AllowOpposingDirections { get; set; } = true;
	public bool HaltPending { get; set; }
	public bool VbaBugCompat { get; set; }

	private readonly IVideoOutput[] _screens;

	public Gba()
	{
		Timing = new GbaTiming( this );
		Memory = new GbaMemory( this );
		Cpu = new ArmCore( this );
		Video = new GbaVideo( this );
		Io = new GbaIo( this );
		Dma = new GbaDmaController( this );
		Timers = new GbaTimerController( this );
		Bios = new GbaBios( this );
		Audio = new GbaAudio( this );
		Savedata = new GbaSavedata( this );
		Hardware = new GbaCartridgeHardware( this );
		Cheats = new GbaCheats( this );

		_screens = [Video];
	}

	public SystemProfile Profile => GbaSystem.Profile;

	IReadOnlyList<IVideoOutput> IEmulatorCore.Screens => _screens;
	IAudioOutput IEmulatorCore.Audio => Audio;
	ISaveData IEmulatorCore.SaveData => Savedata;
	ICheatDevice IEmulatorCore.Cheats => Cheats;
	IMemoryBus IEmulatorCore.Memory => Memory;

	public void SetButtons( int player, ulong pressedMask )
	{
		KeysActive = (ushort)(pressedMask & 0x03FF);
		Io.TestKeypadIrq();
	}

	public void SetMotion( MotionState motion ) => Hardware.SetMotion( motion );

	public Vector2 Rumble => new( Hardware.Rumble );

	public void SaveState( Stream target, byte[] screenshot ) => GbaSerialize.Save( this, target, screenshot );

	public void LoadState( byte[] data ) => GbaSerialize.Load( this, data );

	public void LoadRom( byte[] romData )
	{
		Memory.LoadRom( romData );
		GbaOverrides.Apply( this );
	}

	public void Reset()
	{
		Timing.Clear();
		Memory.Reset();
		Cpu.Reset();
		Video.Reset();
		Io.Reset();
		Dma.Reset();
		Timers.Reset();
		Audio.Reset();
		Savedata.Reset();
		Hardware.Reset();
		Memory.InstallHleBios();
		Cpu.SkipBios();

		Io.ApplySkipBiosState();

		KeysLast = 0x400;
		HaltPending = false;

		CyclesThisFrame = 0;
		FrameCounter = 0;
		TotalCycles = 0;
		IsRunning = true;
		_frameInProgress = false;
		_earlyExit = false;
	}

	public void RunFrame()
	{
		if ( !IsRunning ) return;

		Audio.BeginFrame();

		long startCounter = FrameCounter;
		while ( IsRunning && FrameCounter == startCounter && !Io.LockstepBlocked )
			RunLoop();
	}

	private bool _frameInProgress;
	private long _frameStartCounter;

	private const int StepFrameEventBudget = 4096;

	public bool StepFrame()
	{
		if ( !IsRunning ) return false;
		if ( Io.LockstepBlocked ) return false;

		if ( !_frameInProgress )
		{
			Audio.BeginFrame();
			_frameStartCounter = FrameCounter;
			_frameInProgress = true;
		}

		int budget = 0;
		while ( FrameCounter == _frameStartCounter )
		{
			RunLoop();
			if ( Io.LockstepBlocked || ++budget >= StepFrameEventBudget )
				return false;
		}

		_frameInProgress = false;
		Hardware.FinishRumbleFrame();
		return true;
	}

	private void RunLoop()
	{
		if ( !Dma.CpuBlocked )
			Cpu.Run();
		if ( !Io.LockstepBlocked || Timing.NextEvent <= Cpu.Cycles )
			ProcessEvents();
	}

	private bool _earlyExit;

	public void Interrupt()
	{
		_earlyExit = true;
		Timing.Interrupt();
	}

	private void ProcessEvents()
	{
		Cpu.UpdateOpenBus();

		if ( Cpu.Halted && Cpu.Cycles < Timing.NextEvent )
			Cpu.AdvanceTo( Timing.NextEvent );

		while ( Timing.NextEvent <= Cpu.Cycles )
		{
			Timing.Tick( Cpu.Cycles );
			while ( Dma.CpuBlocked && !_earlyExit )
			{
				Cpu.AdvanceTo( Math.Max( Cpu.Cycles, Timing.NextEvent ) );
				Timing.Tick( Cpu.Cycles );
			}

			if ( Cpu.Halted )
			{
				Cpu.AdvanceTo( Timing.NextEvent );
				if ( Io.IME == 0 || Io.IE == 0 )
					break;
			}

			if ( _earlyExit )
				break;
		}

		_earlyExit = false;
		if ( Dma.CpuBlocked )
			Cpu.AdvanceTo( Math.Max( Cpu.Cycles, Timing.NextEvent ) );
	}
}

