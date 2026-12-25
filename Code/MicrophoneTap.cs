using Sandbox.Audio;

namespace Emulotl;

public sealed class MicrophoneTap : AudioProcessor
{
	private const float MixSampleRate = 44100f;

	private volatile MicrophoneInput _input;

	public void Connect( MicrophoneInput input ) => _input = input;

	protected override void ProcessSingleChannel( AudioChannel channel, Span<float> samples )
	{
		if ( channel.Get() == AudioChannel.Left.Get() )
			_input?.Write( samples, MixSampleRate );

		samples.Clear();
	}
}
