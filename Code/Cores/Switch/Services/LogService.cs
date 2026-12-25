using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class LogService : Service
{
	public override uint Handle( IpcCall call ) => call.Command == 0 ? Open( call, new GameLogger() ) : Unsupported( call );
}

public sealed class GameLogger : Service
{
	private const int HeaderSize = 24;
	private const int FlagsOffset = 16;
	private const int SeverityOffset = 18;
	private const int PayloadOffset = 20;
	private const int TailFlag = 2;
	private const int MessageKey = 2;
	private const int LengthLimit = 5000;

	private readonly StringBuilder _text = new();

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				Add( call.View( call.Sent( 0 ) ) );
				return 0;
			case 1:
				return 0;
			default:
				return Unsupported( call );
		}
	}

	private void Add( ReadOnlySpan<byte> packet )
	{
		if ( packet.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian( packet[PayloadOffset..] ) != packet.Length - HeaderSize )
			return;

		ReadOnlySpan<byte> chunks = packet[HeaderSize..];
		while ( TryReadNumber( ref chunks, out int key ) && TryReadNumber( ref chunks, out int size ) && size >= 0 && size <= chunks.Length )
		{
			if ( key == MessageKey )
				_text.Append( Encoding.UTF8.GetString( chunks[..size] ) );
			chunks = chunks[size..];
		}

		if ( (packet[FlagsOffset] & TailFlag) == 0 && _text.Length < LengthLimit )
			return;

		EmuLog.Write( LogCategory.Core, Level( packet[SeverityOffset] ), _text.ToString().TrimEnd() );
		_text.Clear();
	}

	private static LogLevel Level( byte severity ) => severity switch
	{
		0 => LogLevel.Debug,
		1 => LogLevel.Info,
		2 => LogLevel.Warn,
		_ => LogLevel.GameError,
	};

	private static bool TryReadNumber( ref ReadOnlySpan<byte> data, out int value )
	{
		value = 0;
		for ( int shift = 0; shift < 32 && data.Length > 0; shift += 7 )
		{
			byte part = data[0];
			data = data[1..];
			value |= (part & 0x7F) << shift;
			if ( (part & 0x80) == 0 )
				return true;
		}

		return false;
	}
}
