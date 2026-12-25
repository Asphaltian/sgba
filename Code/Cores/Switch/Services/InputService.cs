using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class InputService( SwitchConsole console ) : Service
{
	private const int VibrationSize = 16;
	private const float LowFrequency = 160f;
	private const float HighFrequency = 320f;

	private ulong _holdType;
	private ulong _handheldActivation;
	private ulong _communicationMode;
	private bool _isVibrationPermitted = true;
	private bool _isMotionUnaltered;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Open( call, new InputResource( console.Input ) );
			case 11:
				console.Input.ActivateTouch();
				return 0;
			case 103:
			case 109:
				console.Input.ActivatePads();
				return 0;
			case 1:
			case 21:
			case 26:
			case 31:
			case 32:
			case >= 40 and <= 67:
			case 69:
			case 70:
			case 72:
			case 73:
			case 75:
			case 76:
			case 78:
			case 79:
			case 81:
			case 87:
			case 88:
			case 91:
			case 92:
			case 102:
			case 104:
			case 107:
			case >= 122 and <= 127:
			case 130:
			case 131:
			case 132:
			case 134:
			case 135:
			case 136:
			case 207:
			case 209:
			case 210:
			case >= 300 and <= 308:
			case 310:
			case 401:
			case 522:
			case 523:
			case 525:
			case 527:
			case 1002:
			case 1004:
				return 0;
			case 68:
				return Reply( call, true );
			case 71:
				call.Write( 0.03f );
				call.Write( 0.4f );
				return 0;
			case 74:
			case 77:
				call.Write( 0f );
				call.Write( 0f );
				return 0;
			case 80:
				return Reply( call, 1u );
			case 82:
				return Reply( call, true );
			case 83:
			case 211:
			case 400:
			case 402:
			case 1003:
				return Reply( call, call.Command == 211 );
			case 84:
				_isMotionUnaltered = call.ReadBool();
				return 0;
			case 85:
				return Reply( call, _isMotionUnaltered );
			case 100:
				console.Input.SupportedStyles = call.ReadUInt32();
				return 0;
			case 101:
				return Reply( call, console.Input.SupportedStyles );
			case 106:
				return Give( call, console.Input.StyleChanged );
			case 108:
				return Reply( call, 1ul );
			case 120:
				call.ReadUInt64();
				_holdType = call.ReadUInt64();
				return 0;
			case 121:
				return Reply( call, _holdType );
			case 128:
				call.ReadUInt64();
				_handheldActivation = call.ReadUInt64();
				return 0;
			case 129:
				return Reply( call, _handheldActivation );
			case 133:
				call.Write( false );
				call.Write( 0u );
				return 0;
			case 200:
				call.Write( 1u );
				call.Write( (call.ReadUInt32() >> 16 & 0xFF) + 1 );
				return 0;
			case 201:
				call.ReadUInt32();
				SetRumble( call.ReadData( VibrationSize, 4 ), 0f );
				return 0;
			case 202:
				call.Write( 0f );
				call.Write( LowFrequency );
				call.Write( 0f );
				call.Write( HighFrequency );
				return 0;
			case 203:
				return Open( call, new VibrationDevices() );
			case 204:
				_isVibrationPermitted = call.ReadBool();
				return 0;
			case 205:
				return Reply( call, _isVibrationPermitted );
			case 206:
				ReadOnlySpan<byte> values = call.View( call.Sent( 1 ) );
				float strength = 0f;
				for ( int i = 0; i + VibrationSize <= values.Length; i += VibrationSize )
					strength = SetRumble( values[i..], strength );
				return 0;
			case 208:
				return Reply( call, 0ul );
			case 309:
				call.Write( 1f );
				return 0;
			case 403:
				return Reply( call, true );
			case 404:
				call.Write( true );
				call.Write( true );
				return 0;
			case 405:
				call.Write( (byte)3 );
				return 0;
			case 406:
				call.Write( (byte)0 );
				call.Write( (byte)0 );
				return 0;
			case 1000:
				call.ReadUInt64();
				_communicationMode = call.ReadUInt64();
				return 0;
			case 1001:
				return Reply( call, _communicationMode );
			default:
				return Unsupported( call );
		}
	}

	private float SetRumble( ReadOnlySpan<byte> value, float strength )
	{
		float low = BinaryPrimitives.ReadSingleLittleEndian( value );
		float high = BinaryPrimitives.ReadSingleLittleEndian( value[8..] );
		strength = Math.Max( strength, Math.Clamp( Math.Max( low, high ), 0f, 1f ) );
		console.Input.Rumble = _isVibrationPermitted ? strength : 0f;
		return strength;
	}
}

public sealed class InputResource( SwitchInput input ) : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => Give( call, input.Shared ),
		_ => Unsupported( call ),
	};
}

public sealed class VibrationDevices : Service
{
	public override uint Handle( IpcCall call ) => call.Command switch
	{
		0 => 0,
		_ => Unsupported( call ),
	};
}
