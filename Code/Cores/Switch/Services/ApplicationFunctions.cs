using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class ApplicationFunctions( SwitchConsole console ) : Service
{
	private const uint NotAvailable = 128 | 2 << 9;
	private const uint PreselectedUser = 2;
	private const uint StoredInConsole = 1;
	private const int LanguagesOffset = 0x302C;
	private const int VersionOffset = 0x3060;
	private const int VersionSize = 16;
	private const int SaveSizeOffset = 0x3080;
	private const int SaveLimitOffset = 0x3148;
	private const int CacheLimitOffset = 0x3180;
	private const int CacheCountOffset = 0x3188;
	private const int ControlSize = 0x4000;

	private readonly KernelEvent _gpuError = new( console.Kernel );
	private readonly KernelEvent _friendInvitation = new( console.Kernel );
	private readonly KernelEvent _notification = new( console.Kernel );
	private readonly KernelEvent _healthWarning = new( console.Kernel );
	private readonly KernelEvent _unknownEvent = new( console.Kernel );
	private readonly byte[] _control = console.Program.Control.Length >= ControlSize ? console.Program.Control : new byte[ControlSize];

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 1:
				return call.ReadUInt32() == PreselectedUser ? Open( call, new AppletStorage( AccountService.LaunchParameter() ) ) : NotAvailable;
			case 20:
				return Reply( call, 0ul );
			case 21:
				return Reply( call, console.Language.ChooseFrom( BinaryPrimitives.ReadUInt32LittleEndian( _control.AsSpan( LanguagesOffset ) ) ).Code );
			case 22:
			case 30:
			case 31:
			case 32:
			case 33:
			case 60:
			case 66:
			case 67:
			case 68:
			case 70:
			case 71:
			case 80:
			case 90:
			case 100:
			case 101:
			case 102:
			case 121:
			case 122:
			case 1001:
				return 0;
			case 25:
				return Reply( call, 0ul );
			case 26:
				call.Write( _control.AsSpan( SaveSizeOffset, 2 * sizeof( ulong ) ), 1 );
				return 0;
			case 27:
				console.SaveData.Create( SaveKind.Cache, call.ReadUInt16() );
				call.Write( StoredInConsole );
				return Reply( call, 0ul );
			case 28:
				call.Write( _control.AsSpan( SaveLimitOffset, 2 * sizeof( ulong ) ), 1 );
				return 0;
			case 29:
				call.Write( (int)BinaryPrimitives.ReadUInt16LittleEndian( _control.AsSpan( CacheCountOffset ) ) );
				call.Write( _control.AsSpan( CacheLimitOffset, sizeof( ulong ) ), sizeof( ulong ) );
				return 0;
			case 23:
				call.Write( _control.AsSpan( VersionOffset, VersionSize ), 1 );
				return 0;
			case 40:
				return Reply( call, true );
			case 50:
				call.Write( console.Kernel.Entropy( 2 ) );
				call.Write( console.Kernel.Entropy( 3 ) );
				return 0;
			case 65:
				return Reply( call, false );
			case 110:
			case 111:
				return Reply( call, 0u );
			case 123:
				return Reply( call, uint.MaxValue );
			case 130:
				return Give( call, _gpuError );
			case 140:
				return Give( call, _friendInvitation );
			case 141:
				return NotAvailable;
			case 150:
				return Give( call, _notification );
			case 160:
				return Give( call, _healthWarning );
			case 210:
				return Give( call, _unknownEvent );
			default:
				return Unsupported( call );
		}
	}
}
