namespace Emulotl.Nds;

public sealed partial class NDS : IEmulatorCore, IMemoryBus
{
	public readonly ARMJIT JIT;
	public ARMv5 ARM9 { get; }
	public ARMv4 ARM7 { get; }
	public GPU GPU { get; }
	public GPU3D GPU3D { get; }
	public SPU SPU { get; }
	public Wifi Wifi { get; }
	public Mic Mic { get; } = new();
	public AREngine AREngine { get; }
	public ComputeRenderer Renderer { get; }

	public byte[] MainRAM = new byte[NdsConstants.MainRamSize];
	public byte[] SharedWRAM = new byte[NdsConstants.SharedWramSize];
	public byte[] ARM7WRAM = new byte[NdsConstants.Arm7WramSize];

	public readonly NDSCartSlot CartSlot;
	public readonly GBACartSlot GBACartSlot = new();

	private readonly NdsAudio _audio = new();
	private readonly NdsSaveData _save = new();
	private readonly IVideoOutput[] _screens;

	public MainThreadQueue MainThread { get; } = new();

	public bool Running { get; private set; }
	public Vector2 Rumble { get; private set; }

	public NDS()
	{
		JIT = new ARMJIT( this );
		ARM9 = new ARMv5( this );
		ARM7 = new ARMv4( this );
		GPU = new GPU( this );
		GPU3D = new GPU3D( this );
		SPU = new SPU( this, _audio );
		Wifi = new Wifi( this );
		AREngine = new AREngine( this );
		CartSlot = new NDSCartSlot( this );
		Renderer = new ComputeRenderer( this );
		_screens = [new NdsScreen( Renderer, 0 ), new NdsScreen( Renderer, 1 )];

		InitDmas();
		InitRtc();
	}

	public SystemProfile Profile => NdsSystem.Profile;

	IReadOnlyList<IVideoOutput> IEmulatorCore.Screens => _screens;
	MicrophoneInput IEmulatorCore.Microphone => Mic.Input;
	IAudioOutput IEmulatorCore.Audio => _audio;
	ICheatDevice IEmulatorCore.Cheats => AREngine;
	ISaveData IEmulatorCore.SaveData => _save;
	IMemoryBus IEmulatorCore.Memory => this;

	public void LoadRom( byte[] romData )
	{
		CartSlot.SetCart( CartCommon.Parse( romData, _save ) );
		GBACartSlot.InsertFor( CartSlot.Cart );
	}

	public void Reset()
	{
		JIT.Reset();
		ARM9.CP15Reset();

		ResetScheduler();
		InitTimings();

		Array.Clear( MainRAM );
		Array.Clear( SharedWRAM );
		Array.Clear( ARM7WRAM );

		ResetMemory();
		ResetInterrupts();
		ResetIpc();
		ResetMath();

		ARM9.Reset();
		ARM7.Reset();

		CPUStop = 0;

		ResetTimers();
		ResetDmas();
		ResetInput();

		GPU.Reset();
		GPU3D.Reset();
		CartSlot.Reset();
		GBACartSlot.Reset();
		SPU.Reset();
		ResetSpi();
		ResetRtc();
		Wifi.Reset();
		Mic.Reset();

		Running = CartSlot.Cart != null;
		if ( Running )
			DirectBoot();
	}

	private void Stop( string reason )
	{
		Platform.Log( LogLevel.Info, $"Stopping emulated console ({reason})" );
		Running = false;
	}

	public void RunFrame()
	{
		_audio.BeginFrame();

		if ( !Running )
			return;

		JIT.Update();
		GPU.TotalScanlines = 0;

		while ( Running && GPU.TotalScanlines == 0 )
		{
			if ( (CPUStop & CPUStop_Sleep) != 0 )
				RunSleep( SysTimestamp + 560190 );
			else
				RunAwake();
		}

		Rumble = GBACartSlot.Cart is CartRumblePak pak && pak.TakeMovement() ? Vector2.One : default;
	}

	private void RunSleep( long frametarget )
	{
		while ( Running && SysTimestamp < frametarget )
		{
			long target = Math.Min( NextTargetSleep(), frametarget );

			ARM9Timestamp = target << ARM9ClockShift;
			ARM7Timestamp = target;
			TimerTimestamp[0] = target;
			TimerTimestamp[1] = target;
			GPU3D.Timestamp = target;
			RunSystemSleep( target );

			if ( (CPUStop & CPUStop_Sleep) == 0 )
				break;
		}

		if ( SysTimestamp >= frametarget )
			GPU.BlankFrame();
	}

	private void RunAwake()
	{
		if ( (CPUStop & CPUStop_Wakeup) == 0 )
			GPU.StartFrame();
		CPUStop &= ~CPUStop_Wakeup;

		while ( Running && GPU.TotalScanlines == 0 )
		{
			long target = NextTarget();
			ARM9Target = target << ARM9ClockShift;
			CurCPU = 0;

			if ( (CPUStop & CPUStop_GXStall) != 0 )
			{
				ARM9Timestamp = Math.Min( ARM9Target, ARM9Timestamp + (GPU3D.CyclesToRunFor() << ARM9ClockShift) );
			}
			else if ( (CPUStop & CPUStop_DMA9) != 0 )
			{
				DMAs[0].Run();
				if ( (CPUStop & CPUStop_GXStall) == 0 ) DMAs[1].Run();
				if ( (CPUStop & CPUStop_GXStall) == 0 ) DMAs[2].Run();
				if ( (CPUStop & CPUStop_GXStall) == 0 ) DMAs[3].Run();
			}
			else
			{
				ARM9.Execute();
			}

			RunTimers( 0 );
			GPU3D.Run();

			target = ARM9Timestamp >> ARM9ClockShift;
			CurCPU = 1;

			while ( ARM7Timestamp < target )
			{
				ARM7Target = target;

				if ( (CPUStop & CPUStop_DMA7) != 0 )
				{
					DMAs[4].Run();
					DMAs[5].Run();
					DMAs[6].Run();
					DMAs[7].Run();
				}
				else
				{
					ARM7.Execute();
				}

				RunTimers( 1 );
			}

			RunSystem( target );

			if ( (CPUStop & CPUStop_Sleep) != 0 )
				break;
		}
	}

	public bool StepFrame()
	{
		RunFrame();
		return true;
	}

	public void SetButtons( int player, ulong pressedMask ) => SetKeyMask( ~(uint)pressedMask & 0xFFF );

	public void SetTouch( bool down, int x, int y )
	{
		if ( down )
		{
			if ( x < 0 ) x = 0; else if ( x > 255 ) x = 255;
			if ( y < 0 ) y = 0; else if ( y > 191 ) y = 191;
			TouchScreen( x, y );
		}
		else
		{
			ReleaseScreen();
		}
	}
}
