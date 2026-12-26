using System.IO;
using System.Threading;

namespace Emulotl.Switch;

public sealed class SwitchCore : IEmulatorCore
{
	private const string FontPath = "fonts/SourceSans3-Regular.ttf";
	private const string ShaderRoot = "switch/shaders";
	private const string DefaultFileName = "program.nro";

	private readonly SwitchScreen _screen = new();
	private Stream _rom;
	private Stream _update;
	private string _fileName = DefaultFileName;
	private string _playerName;
	private SystemLanguage _language = SystemLanguage.English;
	private bool _isHandheld;
	private Renderer _renderer;
	private SwitchConsole _console;
	private readonly GpuJob[] _frameEnds = new GpuJob[GpuQueue.FramesAhead];
	private int _frameEnd;
	private int _shownVersion;
	private int _isPlayRequested;

	public SystemProfile Profile => SwitchSystem.Profile;
	public IReadOnlyList<IVideoOutput> Screens { get; }
	public IAudioOutput Audio => _console.Mixer;
	public ISaveData SaveData => null;
	public Vector2 Rumble => _console.Input.Rumble;
	public MainThreadQueue MainThread { get; } = new();
	public SystemPrompt Prompt => _console?.Applets.Prompt;
	public bool HasExited { get; private set; }

	public SwitchCore()
	{
		Screens = [_screen];
		for ( int i = 0; i < _frameEnds.Length; i++ )
			_frameEnds[i] = new GpuJob( EndFrame );
	}

	public void LoadRom( byte[] romData ) => LoadRom( new MemoryStream( romData ) );

	public void LoadRom( Stream rom ) => _rom = rom;

	public void SetPlayerName( string name ) => _playerName = name;

	public void SetFileName( string name ) => _fileName = name;

	public void SetLanguage( string language ) => _language = SystemLanguage.Find( language );

	public void SetHandheld( bool isHandheld ) => _isHandheld = isHandheld;

	public void Reset()
	{
		Stop();
		_shownVersion = 0;
		IProgram program = ReadProgram();
		FileSystem.Data.CreateDirectory( ShaderRoot );
		_renderer = new Renderer( new PipelineArchive( FileSystem.Data, $"{ShaderRoot}/{program.SaveName}.bin" ) );
		_renderer.Queue.Blocked = RequestPlay;
		_screen.Plans = _renderer.Queue;
		_console = new SwitchConsole( FileSystem.Data, FileSystem.Mounted.ReadAllBytes( FontPath ).ToArray(), program, _renderer ) { Language = _language, IsHandheld = _isHandheld };
		if ( !string.IsNullOrEmpty( _playerName ) )
			_console.PlayerName = _playerName;
	}

	private IProgram ReadProgram()
	{
		StreamFile file = new( _rom );
		if ( GamePackage.OpenFiles( file ) is not { } files )
			return new HomebrewProgram( _fileName, FileReading.ReadAll( file ) );

		KeySet keys = KeySet.Open( FileSystem.Data );
		List<GamePackage> packages = GamePackage.ReadAll( files, keys );
		GamePackage game = GamePackage.FindGame( packages ) ?? throw new InvalidDataException( "The package holds no game" );
		return new GameProgram( game, UpdateFinder.Find( FileSystem.Data, packages, game, keys, out _update ) );
	}

	public void Stop()
	{
		_renderer?.Queue.Close();
		_console?.Stop();
		_update?.Dispose();
		_update = null;
	}

	private void RequestPlay()
	{
		if ( Interlocked.Exchange( ref _isPlayRequested, 1 ) == 0 )
			MainThread.Post( PlayPlans );
	}

	private void PlayPlans()
	{
		Interlocked.Exchange( ref _isPlayRequested, 0 );
		_screen.PlayPlans( MainThread.IsHeld ? PlanScope.All : PlanScope.Unposted );
	}

	public void RunFrame()
	{
		_console.RunFrame();
		HasExited = _console.Kernel.HasExited;
		_frameEnd = (_frameEnd + 1) % GpuQueue.FramesAhead;
		_console.GpuQueue.Wait( _frameEnds[_frameEnd] );
		_console.GpuQueue.Enqueue( _frameEnds[_frameEnd] );
		_renderer.Queue.PostFrame();
	}

	private void EndFrame()
	{
		_renderer.Submit();
		_renderer.Queue.EndFrame();
		FrameImage image = _console.Display.Image;
		if ( image.Version == _shownVersion )
			return;

		_shownVersion = image.Version;
		_screen.Publish( image );
	}

	public bool StepFrame()
	{
		RunFrame();
		return true;
	}

	public void SetButtons( int player, ulong pressedMask ) => _console.Input.Buttons = pressedMask;

	public void SetSticks( StickState left, StickState right )
	{
		_console.Input.Left = left;
		_console.Input.Right = right;
	}

	public void SetTouch( bool down, int x, int y )
	{
		_console.Input.IsTouched = down;
		_console.Input.TouchX = x * Display.PanelWidth / Display.Width;
		_console.Input.TouchY = y * Display.PanelHeight / Display.Height;
	}

	public void SetMotion( MotionState motion ) => _console.Input.Motion.Update( motion.Acceleration, motion.AngularVelocity );

	public void SaveState( Stream target, byte[] screenshot ) => throw new NotSupportedException();

	public void LoadState( byte[] data ) => throw new NotSupportedException();
}
