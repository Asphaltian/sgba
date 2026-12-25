namespace Emulotl.Switch;

public sealed class AudioRendererManager( SwitchConsole console ) : Service
{
	private const uint UnsupportedConfiguration = 153 | 2 << 9;
	private const uint UnsupportedSampleRate = 153 | 3 << 9;
	private const uint BaseRevision = 'R' | 'E' << 8 | 'V' << 16 | '0' << 24;
	private const int RevisionShift = 24;
	private const int SlowRate = 32_000;
	private const int TicksPerSecond = AudioMixer.Rate / AudioMixer.TickSamples;
	private const int MaximumVoices = 1024;
	private const int MaximumCount = 256;
	private const int MaximumSplitters = 1 << 16;

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				uint result = ReadLayout( call, out RendererLayout layout );
				return result != 0 ? result : Open( call, new AudioRendererService( console, new AudioRenderer( console.Kernel, layout ) ) );
			case 1:
				result = ReadLayout( call, out _ );
				return result != 0 ? result : Reply( call, (ulong)GuestMemory.PageSize );
			case 2:
			case 4:
				return Open( call, new AudioDeviceService( console ) );
			default:
				return Unsupported( call );
		}
	}

	private static uint ReadLayout( IpcCall call, out RendererLayout layout )
	{
		int rate = call.ReadInt32();
		int samples = call.ReadInt32();
		int buffers = call.ReadInt32();
		int mixes = call.ReadInt32() + 1;
		int voices = call.ReadInt32();
		int sinks = call.ReadInt32();
		int effects = call.ReadInt32();
		call.ReadUInt32();
		call.ReadUInt32();
		int splitters = call.ReadInt32();
		int destinations = call.ReadInt32();
		call.ReadUInt32();
		uint distance = call.ReadUInt32() - BaseRevision;
		int revision = (int)(distance >> RevisionShift);
		layout = new RendererLayout( revision, rate, samples, buffers, mixes, voices, sinks, effects, splitters, destinations );
		if ( rate is not (SlowRate or AudioMixer.Rate) || samples != rate / TicksPerSecond )
			return UnsupportedSampleRate;

		bool isInRange = buffers is > 0 and <= MaximumCount && mixes is > 0 and <= MaximumCount && voices is > 0 and <= MaximumVoices
			&& sinks is > 0 and <= MaximumCount && effects is >= 0 and <= MaximumCount
			&& splitters is >= 0 and <= MaximumSplitters && destinations is >= 0 and <= MaximumSplitters;
		if ( isInRange && revision is > 0 and <= RendererLayout.LastRevision && distance << (32 - RevisionShift) == 0 )
			return 0;

		EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Audio renderer {layout} is not supported" );
		return UnsupportedConfiguration;
	}
}

public sealed class AudioRendererService : Service
{
	private const uint InvalidUpdate = 153 | 41 << 9;
	private const int MaximumUpdate = 1 << 24;

	private readonly SwitchConsole _console;
	private readonly AudioRenderer _renderer;
	private uint _timeLimit = 100;
	private float _dropFactor = 1f;

	public AudioRendererService( SwitchConsole console, AudioRenderer renderer )
	{
		_console = console;
		_renderer = renderer;
		_console.Mixer.Add( renderer );
	}

	public override uint Handle( IpcCall call )
	{
		switch ( call.Command )
		{
			case 0:
				return Reply( call, (uint)_renderer.Layout.Rate );
			case 1:
				return Reply( call, (uint)_renderer.Layout.SampleCount );
			case 2:
				return Reply( call, (uint)_renderer.Layout.BufferCount );
			case 3:
				return Reply( call, _renderer.IsStarted ? 0u : 1u );
			case 4:
			case 10:
				return Update( call );
			case 5:
				_renderer.IsStarted = true;
				return 0;
			case 6:
				_renderer.IsStarted = false;
				return 0;
			case 7:
				return Give( call, _renderer.Rendered );
			case 8:
				_timeLimit = call.ReadUInt32();
				return 0;
			case 9:
				return Reply( call, _timeLimit );
			case 12:
				_dropFactor = call.ReadSingle();
				return 0;
			case 13:
				return Reply( call, BitConverter.SingleToUInt32Bits( _dropFactor ) );
			default:
				return Unsupported( call );
		}
	}

	public override void OnClosed() => _console.Mixer.Remove( _renderer );

	private uint Update( IpcCall call )
	{
		IpcBuffer input = call.Sent( 0 );
		if ( input.Size > MaximumUpdate )
			return InvalidUpdate;

		call.Memory.Read( input.Address, _renderer.ReserveInput( (int)input.Size ) );
		uint result = _renderer.Update();
		if ( result == 0 )
			call.WriteBytes( call.Received( 0 ), _renderer.Output );
		return result;
	}
}
