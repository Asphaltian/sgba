namespace Emulotl;

[Flags]
public enum LogLevel
{
	Fatal = 0x01,
	Error = 0x02,
	Warn = 0x04,
	Info = 0x08,
	Debug = 0x10,
	Stub = 0x20,
	GameError = 0x40,

	All = 0x7F
}

public enum LogCategory
{
	Core,
	Debug,
	Dma,
	Memory,
	Io,
	Video,
	Audio,
	Bios,
	Save,
	Sio,
	State,
	Hardware,

	Status
}

public static class EmuLog
{
	private static readonly string[] CategoryNames =
	[
		"Core",
		"Debug",
		"DMA",
		"Memory",
		"I/O",
		"Video",
		"Audio",
		"BIOS",
		"Save",
		"SIO",
		"State",
		"Hardware",
		"Status"
	];

	private const LogLevel EnabledLevels = LogLevel.Fatal | LogLevel.Error;

	private static Action<LogCategory, LogLevel, string> _backend;

	public static void SetBackend( Action<LogCategory, LogLevel, string> backend )
	{
		_backend = backend;
	}

	public static bool FilterTest( LogLevel level ) => (EnabledLevels & level) != 0;

	public static string GetCategoryName( LogCategory category ) => CategoryNames[(int)category];

	public static void Write( LogCategory category, LogLevel level, string message )
	{
		if ( !FilterTest( level ) )
			return;

		_backend?.Invoke( category, level, message );
	}

	public static void Write( LogCategory category, LogLevel level, string format, object arg0 )
	{
		if ( !FilterTest( level ) )
			return;

		Write( category, level, string.Format( format, arg0 ) );
	}

	public static void Write( LogCategory category, LogLevel level, string format, object arg0, object arg1 )
	{
		if ( !FilterTest( level ) )
			return;

		Write( category, level, string.Format( format, arg0, arg1 ) );
	}

	public static void Write( LogCategory category, LogLevel level, string format, object arg0, object arg1, object arg2 )
	{
		if ( !FilterTest( level ) )
			return;

		Write( category, level, string.Format( format, arg0, arg1, arg2 ) );
	}

	public static void Write( LogCategory category, LogLevel level, string format, params object[] args )
	{
		if ( !FilterTest( level ) )
			return;

		Write( category, level, string.Format( format, args ) );
	}
}
