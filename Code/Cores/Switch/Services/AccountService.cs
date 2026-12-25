using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public sealed class AccountService( SwitchConsole console ) : Service
{
	private const int UserSize = 16;
	private const int UserListSize = 8;
	private const int SwitchLockOffset = 0x3026;
	private const uint UserNotFound = 124 | 100 << 9;
	private const uint LaunchMagic = 0xC79497CA;
	private const int LaunchSize = 0x88;

	public static ReadOnlySpan<byte> User => "EmulotlPlayerOne"u8;

	public static byte[] LaunchParameter()
	{
		byte[] data = new byte[LaunchSize];
		BinaryPrimitives.WriteUInt32LittleEndian( data, LaunchMagic );
		data[4] = 1;
		User.CopyTo( data.AsSpan( 8 ) );
		return data;
	}

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, 1u );
			case 1:
				return Reply( call, call.ReadData( UserSize, 8 ).SequenceEqual( User ) );
			case 2:
			case 3:
			case 131:
			case 141:
				byte[] users = new byte[UserSize * UserListSize];
				User.CopyTo( users );
				call.WriteBytes( call.Received( 0 ), users );
				return 0;
			case 4:
			case 51:
				call.Write( User, 8 );
				return 0;
			case 5:
				return call.ReadData( UserSize, 8 ).SequenceEqual( User ) ? Open( call, new ProfileService( console, User.ToArray() ) ) : UserNotFound;
			case 50:
				return Reply( call, false );
			case 100:
			case 110:
			case 111:
			case 140:
			case 160:
				return 0;
			case 103:
				return Open( call, new NetworkCheck( console.Kernel ) );
			case 150:
				return Reply( call, console.Program.Control is { Length: > SwitchLockOffset } control && control[SwitchLockOffset] != 0 );
			case 101:
			case 130:
				return call.ReadData( UserSize, 8 ).SequenceEqual( User ) ? Open( call, new NetworkAccountService() ) : UserNotFound;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class ProfileService( SwitchConsole console, byte[] user ) : Service
{
	private const int NameSize = 0x20;
	private const int DetailSize = 0x80;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				call.WriteBytes( call.Received( 0 ), new byte[DetailSize] );
				WriteProfile( call );
				return 0;
			case 1:
				WriteProfile( call );
				return 0;
			case 10:
				return Reply( call, (uint)console.PlayerIcon.Length );
			case 11:
				call.WriteBytes( call.Received( 0 ), console.PlayerIcon );
				return Reply( call, (uint)console.PlayerIcon.Length );
			default:
				return Unsupported( call );
		}
	}

	private void WriteProfile( IpcCall call )
	{
		Span<byte> name = stackalloc byte[NameSize];
		name.Clear();
		Encoding.UTF8.TryGetBytes( console.PlayerName, name[..^1], out _ );
		call.Write( user, 8 );
		call.Write( 0ul );
		call.Write( name, 1 );
	}
}

public sealed class NetworkAccountService : Service
{
	public const uint InternetRequestDenied = 124 | 59 << 9;
	private const ulong AccountId = 1;

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 or 160 => 0,
		1 => Reply( call, AccountId ),
		2 or 3 or 4 or 130 or 170 => InternetRequestDenied,
		_ => Unsupported( call ),
	};
}

public sealed class NetworkCheck : Service
{
	private readonly KernelEvent _completed;

	public NetworkCheck( Kernel kernel )
	{
		_completed = new KernelEvent( kernel );
		_completed.Signal();
	}

	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Give( call, _completed ),
		1 => 0,
		2 => Reply( call, true ),
		3 => NetworkAccountService.InternetRequestDenied,
		_ => Unsupported( call ),
	};
}
