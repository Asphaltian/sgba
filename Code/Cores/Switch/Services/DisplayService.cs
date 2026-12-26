using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class DisplayRootService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 or 1 or 2 => Open( call, new DisplayService( console ) ),
		_ => Unsupported( call ),
	};
}

public sealed class DisplayService( SwitchConsole console ) : Service
{
	private const uint NotFound = 114 | 6 << 9;
	private const ulong DisplayId = 1;
	private const int DisplayNameSize = 0x40;
	private const int ObjectsSize = 4;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 100:
			case 103:
				return Open( call, new BinderService( console ) );
			case 101:
				return Open( call, new SystemDisplayService( console ) );
			case 102:
				return Open( call, new ManagerDisplayService( console ) );
			case 1010:
			case 1011:
				return Reply( call, DisplayId );
			case 1020:
			case 1101:
			case 2101:
				return 0;
			case 1102:
				call.Write( (long)Display.PanelWidth );
				call.Write( (long)Display.PanelHeight );
				return 0;
			case 2020:
				call.ReadData( DisplayNameSize, 1 );
				return OpenLayer( call, call.ReadUInt64() );
			case 2021:
			case 2031:
				console.Display.CloseLayer( call.ReadUInt64() );
				return 0;
			case 2030:
				return CreateLayer( call, console.Display );
			case 2102:
				return Reply( call, (ulong)call.ReadUInt32() );
			case 5202:
				return Give( call, console.Display.VerticalBlank );
			default:
				return Unsupported( call );
		}
	}

	private uint OpenLayer( IpcCall call, ulong layer )
	{
		if ( console.Display.GetLayer( layer ) == null )
			return NotFound;

		call.Write( WriteWindow( call, layer ) );
		return 0;
	}

	public static uint CreateLayer( IpcCall call, Display display )
	{
		ulong layer = display.CreateLayer();
		call.Write( layer );
		call.Write( WriteWindow( call, layer ) );
		return 0;
	}

	private static long WriteWindow( IpcCall call, ulong layer )
	{
		ParcelWriter window = new();
		Span<byte> details = stackalloc byte[0x28];
		details.Clear();
		BinaryPrimitives.WriteInt32LittleEndian( details, 2 );
		BinaryPrimitives.WriteUInt64LittleEndian( details[8..], layer );
		"dispdrv"u8.CopyTo( details[24..] );
		window.Write( details );
		ReadOnlySpan<byte> parcel = window.Finish( ObjectsSize );
		call.WriteBytes( call.Received( 0 ), parcel );
		return parcel.Length;
	}
}

public sealed class SystemDisplayService( SwitchConsole console ) : Service
{
	private const float RefreshRate = 60f;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 1200:
			case 1202:
			case 2204:
				return Reply( call, 0ul );
			case 1203:
				call.Write( console.OutputWidth );
				call.Write( console.OutputHeight );
				return 0;
			case 1204:
			case 2201:
			case 2203:
			case 2205:
			case 2207:
			case 2209:
				return 0;
			case 2312:
				return DisplayService.CreateLayer( call, console.Display );
			case 3200:
				call.Write( console.OutputWidth );
				call.Write( console.OutputHeight );
				call.Write( RefreshRate );
				call.Write( 0u );
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class ManagerDisplayService( SwitchConsole console ) : Service
{
	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 2010:
				return Reply( call, console.Display.CreateLayer() );
			case 2011:
				console.Display.CloseLayer( call.ReadUInt64() );
				return 0;
			case 2012:
				return DisplayService.CreateLayer( call, console.Display );
			case 4201:
			case 4203:
			case 4205:
			case 6000:
			case 6002:
			case 7000:
				return 0;
			default:
				return Unsupported( call );
		}
	}
}

public sealed class BinderService( SwitchConsole console ) : Service
{
	private const uint InvalidLayer = 114 | 1 << 9;

	private readonly ParcelWriter _reply = new();

	public override uint Handle( IpcCall call )
	{
		if ( console.Display.GetLayer( call.ReadUInt32() ) is not { } layer )
			return InvalidLayer;

		switch ( call.Command )
		{
			case 0:
			case 3:
				uint code = call.ReadUInt32();
				ParcelReader input = new( call.View( call.Sent( 0 ) ) );
				_reply.Clear();
				if ( !layer.Transact( code, ref input, _reply ) )
					return call.Wait( layer.FreeSlot );
				call.WriteBytes( call.Received( 0 ), _reply.Finish() );
				return 0;
			case 1:
				return 0;
			case 2:
				return Give( call, layer.FreeSlot );
			default:
				return Unsupported( call );
		}
	}
}
