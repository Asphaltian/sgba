namespace Emulotl.Switch;

public sealed class VoiceScratch
{
	public const int SourceCapacity = 0x3F00;

	public readonly float[] Source = new float[SourceCapacity];
	public readonly byte[] Data = new byte[SourceCapacity * RendererVoice.MaximumChannels * sizeof( float )];
}
