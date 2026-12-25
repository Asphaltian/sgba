using System.Text;

namespace Emulotl.Switch;

public sealed class AudioDeviceService( SwitchConsole console ) : Service
{
	private const int NameSize = 0x100;
	private const int ActiveDevice = 1;
	private const uint ActiveChannels = 2;

	private static readonly string[] _names = ["AudioStereoJackOutput", "AudioBuiltInSpeakerOutput", "AudioTvOutput"];

	private readonly KernelEvent _changed = new( console.Kernel );
	private readonly KernelEvent _inputChanged = new( console.Kernel );
	private readonly KernelEvent _outputChanged = new( console.Kernel );
	private readonly float[] _volumes = [1f, 1f, 1f];
	private bool _isTuned;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 6:
			case 14:
				IpcBuffer target = call.Received( 0 );
				int count = (int)Math.Min( target.Size / NameSize, (ulong)_names.Length );
				byte[] names = new byte[count * NameSize];
				for ( int i = 0; i < count; i++ )
					Encoding.UTF8.GetBytes( _names[i], names.AsSpan( i * NameSize ) );
				call.WriteBytes( target, names );
				return Reply( call, (uint)count );
			case 1:
			case 7:
				SetVolume( Array.IndexOf( _names, call.ReadText( call.Sent( 0 ) ) ), call.ReadSingle() );
				return 0;
			case 2:
			case 8:
				int device = Array.IndexOf( _names, call.ReadText( call.Sent( 0 ) ) );
				call.Write( device < 0 ? 0f : _volumes[device] );
				return 0;
			case 3:
			case 10:
			case 13:
				Span<byte> name = stackalloc byte[NameSize];
				name.Clear();
				Encoding.UTF8.GetBytes( _names[ActiveDevice], name );
				call.WriteBytes( call.Received( 0 ), name );
				return 0;
			case 4:
				return Give( call, _changed );
			case 5:
				return Reply( call, ActiveChannels );
			case 11:
				return Give( call, _inputChanged );
			case 12:
				return Give( call, _outputChanged );
			case 19:
				_isTuned = call.ReadBool();
				return 0;
			case 20:
				return Reply( call, _isTuned );
			default:
				return Unsupported( call );
		}
	}

	private void SetVolume( int device, float volume )
	{
		if ( device < 0 )
			return;

		_volumes[device] = volume;
		if ( device == ActiveDevice )
			console.Mixer.Volume = volume;
	}
}
