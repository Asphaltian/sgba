namespace Emulotl.Switch;

public sealed class SwitchConsole
{
	private const int AddressBits = 36;
	private const string CardRoot = "switch/sdmc";
	private const string CodeRoot = "switch/code";
	private const uint NormalMode = 0;
	private const uint BoostMode = 1;

	private readonly BaseFileSystem _files;
	private readonly byte[] _font;
	private long _frame;

	public IProgram Program { get; }
	public Kernel Kernel { get; }
	public GpuQueue GpuQueue { get; }
	public Driver Driver { get; }
	public Display Display { get; }
	public StorageReader Reader { get; }
	public SwitchInput Input { get; }
	public AudioMixer Mixer { get; }
	public SystemClock Clock { get; }
	public AppletMessages Messages { get; }
	public AppletStack Applets { get; }
	public FileStore Card { get; }
	public SaveDataStorage SaveData { get; }
	public string PlayerName { get; set; } = "Player";
	public SystemLanguage Language { get; init; } = SystemLanguage.English;
	public uint[] PerformanceConfigurations { get; } = [0x00020003, 0x00020004];
	public byte[] PlayerIcon { get; set; } = [];

	public bool IsHandheld
	{
		get => Input.IsHandheld;
		init => Input.IsHandheld = value;
	}

	public uint PerformanceMode => IsHandheld ? NormalMode : BoostMode;
	public int OutputWidth => IsHandheld ? Display.PanelWidth : Display.Width;
	public int OutputHeight => IsHandheld ? Display.PanelHeight : Display.Height;

	public SwitchConsole( BaseFileSystem files, byte[] font, IProgram program, IGpuRenderer renderer )
	{
		_files = files;
		_font = font;
		Program = program;
		Kernel = new Kernel( new GuestMemory( program.MemorySize, AddressBits, Kernel.HostThreads ) );
		Reader = new StorageReader( Kernel );
		GpuQueue = new GpuQueue( Kernel.Memory );
		Driver = new Driver( Kernel, GpuQueue, renderer );
		Display = new Display( Kernel, Driver.Maps, GpuQueue, renderer );
		Input = new SwitchInput( Kernel );
		Mixer = new AudioMixer( Kernel );
		Clock = new SystemClock( Kernel, DateTimeOffset.Now );
		Messages = new AppletMessages( Kernel );
		Applets = new AppletStack( Messages );
		Card = new FileStore( files, CardRoot );
		SaveData = new SaveDataStorage( files, program );
		Kernel.ConnectPort = OpenPort;
		program.Start( this );
		files.CreateDirectory( CodeRoot );
		Kernel.Code.Recompiler.Open( new CodeArchive( files, $"{CodeRoot}/{program.SaveName}.bin", program.CodeId ) );
	}

	private Service OpenPort( string name ) => name == "sm:" ? new ServiceManager( this ) : null;

	public void RunFrame()
	{
		Applets.Update();
		Input.Update();
		Mixer.SamplesWritten = 0;
		Kernel.RunUntil( ++_frame * Kernel.CyclesPerFrame );
	}

	public void Stop()
	{
		Kernel.Stop();
		Reader.Stop();
		GpuQueue.Stop();
		Driver.VideoQueue.Stop();
		Kernel.Code.Recompiler.Close();
	}

	public byte[] ReadSystemFont() => _font;

	public Service Connect( string name ) => name switch
	{
		"acc:u0" or "acc:u1" => new AccountService( this ),
		"aoc:u" => new AddOnContentService( this ),
		"apm" or "apm:p" => new PerformanceService( this ),
		"appletOE" or "appletAE" => new AppletService( this ),
		"audout:u" => new AudioOutManager( this ),
		"audren:u" => new AudioRendererManager( this ),
		"bcat:u" or "bcat:a" or "bcat:m" or "bcat:s" => new DeliveryCacheFactory( Kernel ),
		"bsd:u" or "bsd:s" => new SocketService(),
		"bt" => new BluetoothService( Kernel ),
		"btm:u" => new BluetoothManagerFactory( Kernel ),
		"caps:su" => new ScreenshotService(),
		"csrng" => new RandomService(),
		"ectx:aw" => new ErrorContextService(),
		"fatal:u" => new FatalService( this ),
		"friend:u" or "friend:a" or "friend:v" or "friend:m" or "friend:s" => new FriendServiceFactory( Kernel ),
		"fsp-srv" => new FileSystemProxy( this ),
		"hid" => new InputService( this ),
		"hwopus" => new OpusDecoderManager(),
		"lm" => new LogService(),
		"mm:u" => new ClockRequestService(),
		"nfp:user" or "nfc:user" or "nfc:mf:u" => new NearFieldFactory( Kernel ),
		"ngc:u" => new WordFilterService(),
		"ngct:u" => new TextFilterService(),
		"nifm:u" or "nifm:a" or "nifm:s" => new NetworkInterfaceFactory( Kernel ),
		"nsd:u" or "nsd:a" => new ServerNameService(),
		"nvdrv" or "nvdrv:a" or "nvdrv:s" or "nvdrv:t" => new DriverService( this ),
		"olsc:u" => new SaveBackupService(),
		"pctl" or "pctl:a" or "pctl:s" or "pctl:r" => new ParentalControlFactory(),
		"pl:u" => new FontService( this ),
		"prepo:u" => new PlayReportService( this ),
		"psm" => new BatteryService( this ),
		"set" => new SettingsService( this ),
		"set:sys" => new SystemSettingsService(),
		"sfdnsres" => new NameResolverService(),
		"ssl" => new SecureSocketService(),
		"time:u" or "time:a" or "time:s" or "time:r" or "time:su" => new TimeService( Clock ),
		"vi:u" or "vi:s" or "vi:m" => new DisplayRootService( this ),
		_ => null,
	};
}
