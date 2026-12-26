using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Sandbox.Rendering;

namespace Emulotl;

public sealed partial class EmulatorComponent : Component
{
	public static EmulatorComponent Current { get; private set; }

	public GameEntry Rom { get; private set; }
	public SystemProfile Profile { get; private set; }
	public IEmulatorCore Core => _coreThread?.Core;
	public RewindHistory RewindHistory => _coreThread?.Rewind;
	public IReadOnlyList<Texture> ScreenTextures { get; private set; } = [];
	public bool IsReady { get; private set; }
	public SystemPrompt Prompt => IsReady ? Core?.Prompt : null;
	public string ErrorMessage { get; private set; }

	private SoundStream _audioStream;
	private SoundHandle _soundHandle;
	private string _savePath;
	private CameraComponent _camera;
	private readonly SemaphoreSlim _coreGate = new( 1, 1 );
	private EmulatorCoreThread _coreThread;
	private double _frameTime;
	private Stopwatch _videoClock;
	private double _nextVideoFrameDue;
	private FramePacer _pacer;

	private const int AudioPrefillFrames = 4;
	private const int AudioHighWaterFrames = 6;
	private const int MaxPendingFrames = 6;
	private const int MinimumRomSize = 192;
	private const int SyncWaitMilliseconds = 50;
	private const float StickDeadzone = 0.3f;
	private const float StartTapSeconds = 0.1f;
	private const float RumbleThreshold = 1f / 128f;
	private const int RumbleMilliseconds = 67;

	private int _inputKeys;
	private int _touchState;
	private long _sticks;
	private bool _isLeaving;
	private bool _videoFramePending;
	private RewindPoint _pictureWanted;
	private bool _paused;
	private bool _isRumbling;
	private bool _coreHalted;
	private int _inputCooldown;
	private RealTimeUntil _startTapEnds;
	private readonly MotionSource _motionSource = new();
	private bool _initCoreOnUpdate;
	private int _initDeferFrames;
	private int _starts;
	private string _stateBasePath;
	private System.IO.Stream _romStream;
	private RealTimeSince _sessionTime;

	protected override void OnStart()
	{
		Current = this;
		EmulatorSystems.EnsureRegistered();
		EmuLog.SetBackend( LogBackend );
		_camera = Scene.Camera;

		if ( Networking.IsClient )
			return;

		if ( GameLaunch.Take() is not { } launch )
		{
			Game.ReturnToMenu();
			return;
		}

		SetRom( launch.Rom );
		_initCoreOnUpdate = true;
		if ( launch.Visibility is { } visibility )
			_ = NetworkManager.Current?.HostAsync( launch.Rom, visibility );
	}

	private void SetRom( GameEntry rom )
	{
		Rom = rom;
		Profile = SystemRegistry.ById( rom.SystemId );
		_frameTime = 1.0 / Profile.NativeFps;
		_pacer = new FramePacer( _frameTime, Profile.AudioSamplesPerFrame );

		string baseName = System.IO.Path.GetFileNameWithoutExtension( rom.Path );
		_savePath = $"saves/{baseName}.sav";
		_stateBasePath = $"states/{baseName}";
	}

	public void Restart( GameEntry rom ) => Restart( rom, state: null );

	private void Restart( GameEntry rom, byte[] state )
	{
		EndLinkedMode();
		TearDownCore();
		ErrorMessage = null;
		SetRom( rom );
		_ = InitCoreAsync( state );
	}

	public void Fail( string message )
	{
		ErrorMessage = message;
		Mouse.Visibility = MouseVisibility.Visible;
	}

	private void TearDownCore()
	{
		_starts++;
		StopScripts();
		EmulatorCoreThread coreThread = _coreThread;
		_coreThread = null;
		coreThread?.End();

		IEmulatorCore core = coreThread?.Core;
		EnterCore( core );
		try
		{
			if ( core?.SaveData is { Data.Length: > 0 } saveData )
				FileSystem.Data.Save( _savePath, saveData.Data );

			if ( core != null )
			{
				core.Stop();
				DisposeScreens( core );
			}

			ScreenTextures = [];
		}
		finally
		{
			_romStream?.Dispose();
			_romStream = null;
			_coreGate.Release();
		}

		StopAudioStream();
		_videoClock = null;
		_nextVideoFrameDue = 0;
		_videoFramePending = false;
		_inputCooldown = 0;
		_initCoreOnUpdate = false;
		_initDeferFrames = 0;
		_paused = false;
		_coreHalted = false;
		_isLeaving = false;
		ReleaseInput();
		IsReady = false;
	}

	private async Task InitCoreAsync( byte[] state = null )
	{
		int start = ++_starts;
		System.IO.Stream rom = null;
		try
		{
			rom = Rom.FileSystem.OpenRead( Rom.Path );
			if ( rom.Length < MinimumRomSize )
			{
				Fail( "#error.corrupt" );
				EmuLog.Write( LogCategory.Core, LogLevel.Error, $"{Rom.Path} is too small to be a {Profile.DisplayName} ROM" );
				return;
			}

			IEmulatorCore core = Profile.CreateCore();
			core.SetPlayerName( Connection.Local?.DisplayName );
			core.SetLanguage( Game.Language.SelectedCode );
			core.SetHandheld( GamePreferences.PlayHandheld );
			core.SetFileName( System.IO.Path.GetFileName( Rom.Path ) );
			core.LoadRom( rom );

			if ( core.SaveData != null && FileSystem.Data.FileExists( _savePath ) )
			{
				byte[] saveData = FileSystem.Data.ReadAllBytes( _savePath ).ToArray();
				core.SaveData.Load( saveData );
			}

			if ( NetworkManager.Current?.IsActive != true )
				core.Cheats?.Apply( CheatList.ReadActive( Rom ) );

			await GameTask.RunInThreadAsync( core.Reset );
			if ( start != _starts )
			{
				core.Stop();
				return;
			}

			_romStream = rom;
			rom = null;
			InitScreens( core, ComputeAutoScale() );
			ScreenTextures = [.. core.Screens.Select( s => s.OutputTexture )];

			StartAudioStream();

			_coreThread = new EmulatorCoreThread( core, _coreGate, ReadInputKeysActive, ReadSticks, ReadTouchState, LogCoreThreadError, LogCoreThreadReset );
			_coreThread.Sync.LoadCoreOptions( audioSync: true, videoSync: true, framesAhead: Profile.FramesAhead );
			_coreThread.Sync.AudioHighWater = Profile.AudioSamplesPerFrame * AudioHighWaterFrames;
			ResetVideoClock();
			_coreThread.Start();
			if ( state != null )
				LoadStateBytes( state, renderFrame: _paused );
			if ( _coreHalted )
				_coreThread.SetPaused( true );

			_sessionTime = 0;
			AchievementManager.OnSessionStarted();
			IsReady = true;
			if ( NetworkManager.Current?.IsActive != true )
				ScriptList.Resume( this );
			ApplyGameplayCursor();
		}
		catch ( Exception ex )
		{
			if ( start != _starts )
				return;

			Fail( (ex as RomException)?.Text ?? "#error.start_failed" );
			EmuLog.Write( LogCategory.Core, LogLevel.Fatal, $"Failed to start {Rom.Path}: {ex}" );
		}
		finally
		{
			rom?.Dispose();
		}
	}

	private void InitScreens( IEmulatorCore core, int scale )
	{
		foreach ( IVideoOutput screen in core.Screens )
		{
			screen.InitGpu( scale );
			screen.ReproduceClassicFeel = GamePreferences.ReproduceClassicFeel;
			ShowScreen( screen );
		}
	}

	private void DisposeScreens( IEmulatorCore core )
	{
		foreach ( IVideoOutput screen in core.Screens )
			DisposeScreen( screen );
	}

	private void ShowScreen( IVideoOutput screen )
	{
		if ( _camera.IsValid() && screen.RenderCommandList != null )
			_camera.AddCommandList( screen.RenderCommandList, Stage.AfterOpaque, 0 );
	}

	private void HideScreen( IVideoOutput screen )
	{
		if ( _camera.IsValid() && screen.RenderCommandList != null )
			_camera.RemoveCommandList( screen.RenderCommandList );
	}

	private void DisposeScreen( IVideoOutput screen )
	{
		HideScreen( screen );
		screen.DisposeGpu();
	}

	private void StopAudioStream()
	{
		if ( _soundHandle is { IsValid: true } )
			_soundHandle.Volume = 0;
		_audioStream?.Dispose();
		_audioStream = null;
	}

	private void StartAudioStream()
	{
		try
		{
			InitAudioStream();
		}
		catch ( Exception ex )
		{
			_audioStream = null;
			EmuLog.Write( LogCategory.Audio, LogLevel.Error, $"Audio stream failed: {ex.Message}" );
		}
	}

	private void InitAudioStream()
	{
		StopAudioStream();

		int sampleRate = Profile.AudioSampleRate;
		int channels = Profile.AudioChannels;
		int samplesPerFrame = Profile.AudioSamplesPerFrame;

		_audioStream = new SoundStream( sampleRate, channels );
		_audioStream.WriteData( new short[samplesPerFrame * channels * AudioPrefillFrames] );
		_soundHandle = _audioStream.Play( volume: SoundVolume );
		_soundHandle.SpacialBlend = 0f;
		_soundHandle.OcclusionEnabled = false;
		_soundHandle.DistanceAttenuation = false;
		_soundHandle.AirAbsorption = false;
		_soundHandle.Stop( float.MaxValue );
	}

	public bool HasTouchscreen => Profile?.HasTouchscreen == true;

	public bool IsWaitingForPicture
	{
		get
		{
			if ( _coreThread?.Core.Screens is not { } screens )
				return false;

			for ( int i = 0; i < screens.Count; i++ )
			{
				if ( screens[i].IsWaiting )
					return true;
			}

			return false;
		}
	}

	private const float CursorMouseWakeThreshold = 5f;
	private const float CursorStickDeadzone = 0.05f;
	private bool _cursorGamepadMode;

	public void ApplyGameplayCursor()
	{
		if ( !HasTouchscreen || _spectating )
		{
			Mouse.Visibility = MouseVisibility.Hidden;
			return;
		}

		_cursorGamepadMode = false;
		Mouse.Visibility = MouseVisibility.Visible;
	}

	private void UpdateGameplayCursor( InputButton[] buttons, float stickX, float stickY )
	{
		if ( !HasTouchscreen )
			return;

		float rsx = Input.GetAnalog( InputAnalog.RightStickX );
		float rsy = Input.GetAnalog( InputAnalog.RightStickY );
		bool stickActive =
			Math.Abs( stickX ) > CursorStickDeadzone || Math.Abs( stickY ) > CursorStickDeadzone ||
			Math.Abs( rsx ) > CursorStickDeadzone || Math.Abs( rsy ) > CursorStickDeadzone;
		bool gamepadActive = stickActive || AnyButtonHeld( buttons, stickX, stickY );
		bool mouseMoved = !stickActive && Mouse.Delta.Length > CursorMouseWakeThreshold;

		if ( _cursorGamepadMode )
		{
			if ( mouseMoved )
				_cursorGamepadMode = false;
		}
		else if ( gamepadActive )
		{
			_cursorGamepadMode = true;
		}

		Mouse.Visibility = _cursorGamepadMode ? MouseVisibility.Hidden : MouseVisibility.Visible;
	}

	private float SoundVolume => _paused ? 0f : GamePreferences.GameVolume / (float)GamePreferences.MaxVolume;

	protected override void OnUpdate()
	{
		ReconcileLinkedMode();
		_voice.Update( OpenMicrophone );

		if ( _coreThread != null )
			AchievementManager.OnSessionTime( _sessionTime );

		if ( _linkedClient )
		{
			if ( _timeSinceClientPacket > ClientHostTimeoutSeconds )
			{
				ResumeSoloAfterHostLost();
				return;
			}

			PollInput();
			TickLinkedClient();
			RestoreAudioStreamIfNeeded();
			return;
		}

		if ( _spectating )
		{
			RestoreAudioStreamIfNeeded();
			return;
		}

		if ( IsLinkedHost )
		{
			RescaleGpuIfNeeded();
			PollInput();
			TickLinkedHost();
			RestoreAudioStreamIfNeeded();
			return;
		}

		if ( !StartCoreWhenReady() )
			return;

		if ( _coreThread.HasCrashed )
		{
			Exception failure = _coreThread.Failure.GetBaseException();
			TearDownCore();
			Fail( (failure as RomException)?.Text ?? "#error.crashed" );
			return;
		}

		if ( _coreThread.Core.HasExited && !_isLeaving )
		{
			_isLeaving = true;
			SceneFade.Leave( () => _ = NetworkManager.Current.ReturnToMenuAsync() );
		}

		ReconcileCorePause();
		RescaleGpuIfNeeded();

		PollInput();
		_coreThread.SetMotion( _motionSource.Sample() );
		UpdateRumble( _coreThread.Core.Rumble );
		RestoreAudioStreamIfNeeded();
	}

	private void UpdateRumble( Vector2 level )
	{
		if ( !GamePreferences.Vibration )
			level = default;

		bool wasRumbling = _isRumbling;
		_isRumbling = !_paused && Math.Max( level.x, level.y ) > RumbleThreshold;
		if ( _isRumbling )
			Input.TriggerHaptics( level.x, level.y, duration: RumbleMilliseconds );
		else if ( wasRumbling )
			Input.StopAllHaptics();
	}

	private bool StartCoreWhenReady()
	{
		if ( _initCoreOnUpdate )
		{
			if ( ShouldDeferInitialCore() )
				return false;

			_initCoreOnUpdate = false;
			_initDeferFrames = 0;
			_ = InitCoreAsync();
		}

		return IsReady && _coreThread?.Core != null;
	}

	private void RestoreAudioStreamIfNeeded()
	{
		if ( _audioStream == null || _soundHandle is { IsValid: true } )
			return;

		StartAudioStream();
	}

	private bool ShouldDeferInitialCore()
	{
		if ( (int)Screen.Width != 1024 || (int)Screen.Height != 1024 )
			return false;

		if ( _initDeferFrames++ >= 5 )
			return false;

		return true;
	}

	private void EnterLocalCore( IEmulatorCore core )
	{
		if ( _linkSession?.Local is { } console )
			console.Enter();
		else
			EnterCore( core );
	}

	private void ExitLocalCore()
	{
		if ( _linkSession?.Local is { } console )
			console.Exit();
		else
			_coreGate.Release();
	}

	private void EnterCore( IEmulatorCore core )
	{
		if ( core?.MainThread is { } mainThread )
			mainThread.WaitFor( _coreGate );
		else
			_coreGate.Wait();
	}

	private ushort ReadInputKeysActive()
	{
		return (ushort)(Interlocked.CompareExchange( ref _inputKeys, 0, 0 ) | Interlocked.CompareExchange( ref _scriptKeys, 0, 0 ));
	}

	private long ReadSticks()
	{
		return Interlocked.Read( ref _sticks );
	}

	private int ReadTouchState()
	{
		return Interlocked.CompareExchange( ref _touchState, 0, 0 );
	}

	public void SetUiTouch( bool down, float fx, float fy )
	{
		if ( !down || !HasTouchscreen )
		{
			Interlocked.Exchange( ref _touchState, TouchState.Released );
			return;
		}

		ScreenSpec screen = Profile.Screens[^1];
		int x = Math.Clamp( (int)(fx * screen.Width), 0, screen.Width - 1 );
		int y = Math.Clamp( (int)(fy * screen.Height), 0, screen.Height - 1 );
		Interlocked.Exchange( ref _touchState, TouchState.Pack( x, y ) );
	}

	private void ResetVideoClock()
	{
		_videoClock ??= new Stopwatch();
		_videoClock.Restart();
		_nextVideoFrameDue = 0;
		_pacer?.Reset();
	}

	private void RunOnCoreThread( Action<IEmulatorCore> action )
	{
		_coreThread?.RunFunction( action );
	}

	private int ComputeAutoScale()
	{
		int screenWidth = Screen.Width > 0 ? (int)Screen.Width : 1920;
		int screenHeight = Screen.Height > 0 ? (int)Screen.Height : 1080;
		ScreenSpec native = Profile?.Screens is { Length: > 0 } screens ? screens[0] : new ScreenSpec( 240, 160 );
		return Math.Clamp( Math.Min( screenWidth / native.Width, screenHeight / native.Height ), 1, 8 );
	}

	private void RescaleGpuIfNeeded()
	{
		if ( _paused )
			return;

		IEmulatorCore core = LocalCore;
		if ( core == null || core.Screens.Count == 0 )
			return;

		int desiredScale = ComputeAutoScale();
		if ( core.Screens[0].GpuScale == desiredScale )
			return;

		EnterLocalCore( core );
		try
		{
			if ( LocalCore != core || core.Screens.Count == 0 )
				return;

			if ( core.Screens[0].GpuScale == desiredScale )
				return;

			foreach ( IVideoOutput screen in core.Screens )
				HideScreen( screen );
			InitScreens( core, desiredScale );
			ScreenTextures = [.. core.Screens.Select( s => s.OutputTexture )];

			_videoFramePending = true;
			_coreThread?.Sync.ForceFrame();
		}
		finally
		{
			ExitLocalCore();
		}
	}

	protected override void OnPreRender()
	{
		if ( IsLinkedHost )
		{
			PresentLinkedHost();
			return;
		}

		if ( _linkedClient || _spectating )
		{
			PresentClientVideo();
			return;
		}

		if ( Core is { Screens.Count: > 0 } core )
			CaptureSpectatorVideo( core.Screens );

		WaitForPostedCoreFrame();
		UploadPendingVideoFrame();
	}

	private void WaitForPostedCoreFrame()
	{
		EmulatorCoreThread coreThread = _coreThread;
		EmulatorCoreSync sync = coreThread?.Sync;
		MainThreadQueue mainThread = coreThread?.Core.MainThread;
		mainThread?.RunPending();

		if ( sync == null )
			return;

		if ( _videoClock == null )
			ResetVideoClock();

		bool isDue = _pacer.IsDue( _videoClock.Elapsed.TotalSeconds );
		if ( isDue && (sync.FramesAhead > 1 ? sync.TryTakeFrame() : sync.WaitFrameStart( mainThread )) )
		{
			int queued = _audioStream?.QueuedSampleCount ?? 0;
			_pacer.Advance( _videoClock.Elapsed.TotalSeconds, queued );
			if ( TakePostedFrame( coreThread ) )
				_pacer.WatchReserve( queued );
		}

		while ( _pacer.IsRefilling && sync.TryTakeFrame() )
		{
			_pacer.CountRefill();
			TakePostedFrame( coreThread );
			_pacer.WatchReserve( _audioStream?.QueuedSampleCount ?? 0 );
		}
	}

	private bool TakePostedFrame( EmulatorCoreThread coreThread )
	{
		int channels = Profile?.AudioChannels ?? 2;
		int highWater = (Profile?.AudioSamplesPerFrame ?? 0) * AudioHighWaterFrames;

		if ( !coreThread.PostedFrames.TryDequeue( out FramePacket frame ) )
			return false;

		bool hasSound = _audioStream != null && frame.AudioSamples > 0;
		if ( hasSound && _audioStream.QueuedSampleCount <= highWater )
			_audioStream.WriteData( frame.Audio.AsSpan( 0, frame.AudioSamples * channels ) );

		SendSpectatorAudio( frame );
		coreThread.Sync.ConsumeAudio( frame.AudioSamples );

		if ( frame.SaveData != null )
			FileSystem.Data.Save( _savePath, frame.SaveData );

		RunScripts( coreThread.Core );
		_pictureWanted = frame.RewindPoint ?? _pictureWanted;
		foreach ( IVideoOutput screen in coreThread.Core.Screens )
			screen.TakeFrame();
		_videoFramePending = true;
		return hasSound;
	}

	private void UploadPendingVideoFrame()
	{
		IEmulatorCore core = Core;
		if ( core == null || !_videoFramePending )
			return;

		bool uploaded = false;
		foreach ( IVideoOutput screen in core.Screens )
		{
			if ( screen.UploadAndBuildCommandList() )
				uploaded = true;
		}

		if ( uploaded )
		{
			_videoFramePending = false;
			_spectatorCapturePending = true;
			TakeRewindPicture( core );
		}
	}

	private void TakeRewindPicture( IEmulatorCore core )
	{
		RewindPoint point = _pictureWanted;
		_pictureWanted = null;
		if ( point != null )
			core.Screens[0].CaptureScreenshotAsync( pixels => point.Picture = pixels );
	}

	private void PollInput()
	{
		if ( _paused )
			return;

		if ( Prompt is { IsCovering: true } )
		{
			ReleaseInput();
			_inputCooldown = 2;
			return;
		}

		InputButton[] buttons = Profile?.Buttons;
		if ( buttons == null )
			return;

		float stickX = Input.GetAnalog( InputAnalog.LeftStickX );
		float stickY = Input.GetAnalog( InputAnalog.LeftStickY );

		UpdateGameplayCursor( buttons, stickX, stickY );

		if ( _inputCooldown > 0 )
		{
			if ( AnyButtonHeld( buttons, stickX, stickY ) )
				return;

			_inputCooldown = 0;
		}

		ulong mask = 0;
		for ( int i = 0; i < buttons.Length; i++ )
		{
			if ( IsButtonPressed( buttons[i], stickX, stickY ) || !_startTapEnds && IsStart( buttons[i] ) )
				mask |= 1UL << i;
		}

		Interlocked.Exchange( ref _inputKeys, (int)mask );
		if ( Profile.Sticks is [var left, var right] )
			Interlocked.Exchange( ref _sticks, StickState.Pack( ReadStick( left ), ReadStick( right ) ) );
	}

	public void TapStart() => _startTapEnds = StartTapSeconds;

	private static bool IsStart( in InputButton button ) => Input.GetButtonOrigin( button.ActionName ) == nameof( GamepadCode.SwitchRightMenu );

	private static StickState ReadStick( in InputStick stick )
	{
		var tilt = new Vector2( Input.GetAnalog( stick.Horizontal ), -Input.GetAnalog( stick.Vertical ) );
		tilt.x += ReadKey( stick.Right ) - ReadKey( stick.Left );
		tilt.y += ReadKey( stick.Up ) - ReadKey( stick.Down );
		tilt = tilt.ClampLength( 1f );
		return new StickState( tilt.x, tilt.y );
	}

	private static float ReadKey( string action ) => Input.Down( action ) ? 1f : 0f;

	private static bool IsButtonPressed( in InputButton button, float stickX, float stickY )
	{
		if ( Input.Down( button.ActionName ) )
			return true;

		return button.Dpad switch
		{
			DpadDirection.Up => stickY < -StickDeadzone,
			DpadDirection.Down => stickY > StickDeadzone,
			DpadDirection.Left => stickX < -StickDeadzone,
			DpadDirection.Right => stickX > StickDeadzone,
			_ => false,
		};
	}

	private static bool AnyButtonHeld( InputButton[] buttons, float stickX, float stickY )
	{
		for ( int i = 0; i < buttons.Length; i++ )
		{
			if ( IsButtonPressed( buttons[i], stickX, stickY ) )
				return true;
		}

		return false;
	}

	public void SetPaused( bool paused )
	{
		_paused = paused;

		if ( paused )
			ReleaseInput();
		else
			_inputCooldown = 2;

		if ( _soundHandle is { IsValid: true } )
			_soundHandle.Volume = SoundVolume;

		ReconcileCorePause();
	}

	private void ReleaseInput()
	{
		Interlocked.Exchange( ref _inputKeys, 0 );
		Interlocked.Exchange( ref _sticks, 0 );
	}

	private void ReconcileCorePause()
	{
		bool networked = NetworkManager.Current?.IsActive == true;
		bool shouldHalt = _paused && !networked;
		if ( shouldHalt == _coreHalted )
			return;

		_coreHalted = shouldHalt;
		_coreThread?.SetPaused( shouldHalt );
		if ( !shouldHalt )
			ResetVideoClock();
	}

	public string GetStatePath( int slot ) => $"{_stateBasePath}.ss{slot}";

	public void CreateSuspendPoint( int slot )
	{
		IEmulatorCore core = Core;
		if ( core == null )
			return;

		string path = GetStatePath( slot );
		try
		{
			byte[] data;
			EnterCore( core );
			try
			{
				if ( Core != core )
					return;

				byte[] screenshot = core.Screens[0].CaptureScreenshot();
				data = core.SaveState( screenshot );
			}
			finally
			{
				_coreGate.Release();
			}

			FileSystem.Data.Save( path, data );
			EmuLog.Write( LogCategory.State, LogLevel.Info, $"Suspend point created in slot {slot}" );
		}
		catch ( Exception ex )
		{
			EmuLog.Write( LogCategory.State, LogLevel.Error, $"Failed to create suspend point {slot}: {ex.Message}" );
		}
	}

	public void LoadSuspendPoint( int slot )
	{
		string path = GetStatePath( slot );
		RunOnCoreThread( core =>
		{
			if ( !FileSystem.Data.FileExists( path ) )
			{
				EmuLog.Write( LogCategory.State, LogLevel.Warn, $"No suspend point in slot {slot}" );
				return;
			}

			byte[] data = FileSystem.Data.ReadAllBytes( path ).ToArray();
			core.LoadState( data );
			EmuLog.Write( LogCategory.State, LogLevel.Info, $"Suspend point loaded from slot {slot}" );
		} );
	}

	public void LoadSharedPoint( byte[] data ) => RunOnCoreThread( core =>
	{
		byte[] before = core.SaveState( null );
		try
		{
			core.LoadState( data );
		}
		catch
		{
			core.LoadState( before );
			throw;
		}
	} );

	public void Rewind( int age )
	{
		RewindHistory history = RewindHistory;
		RunOnCoreThread( core => core.LoadState( history.TakeBack( age ) ) );
	}

	public void ApplyCheats( IReadOnlyList<string> codes ) => RunOnCoreThread( core => core.Cheats?.Apply( codes ) );

	public void StopEnhancements()
	{
		ApplyCheats( [] );
		StopScripts();
	}

	public void KeepPicture()
	{
		if ( LocalCore is { Screens.Count: > 0 } core )
			Thumbnails.KeepSnap( Rom, core.Screens[0] );
	}

	public void ResetEmulator()
	{
		_coreThread?.Reset();
	}

	protected override void OnDestroy()
	{
		_voice.Stop();
		EndLinkedMode();
		TearDownCore();
		_camera = null;
		if ( Current == this )
			Current = null;
	}

	private void LogCoreThreadError( string message )
	{
		EmuLog.Write( LogCategory.Core, LogLevel.Fatal, message );
	}

	private void LogCoreThreadReset()
	{
		EmuLog.Write( LogCategory.Core, LogLevel.Info, "Emulator reset" );
	}

	private static void LogBackend( LogCategory category, LogLevel level, string message )
	{
		string formatted = $"{EmuLog.GetCategoryName( category )}: {message}";

		if ( (level & (LogLevel.Fatal | LogLevel.Error)) != 0 )
			Log.Error( formatted );
		else if ( (level & (LogLevel.Warn | LogLevel.GameError)) != 0 )
			Log.Warning( formatted );
		else
			Log.Info( formatted );
	}
}
