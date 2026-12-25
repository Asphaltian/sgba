namespace Emulotl.Switch;

public sealed class ClockRequestService : Service
{
	private uint _lastRequest;
	private uint _rate;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
			case 1:
			case 5:
				return 0;
			case 2:
			case 6:
				call.ReadUInt32();
				_rate = call.ReadUInt32();
				return 0;
			case 3:
			case 7:
				return Reply( call, _rate );
			case 4:
				return Reply( call, ++_lastRequest );
			default:
				return Unsupported( call );
		}
	}
}
