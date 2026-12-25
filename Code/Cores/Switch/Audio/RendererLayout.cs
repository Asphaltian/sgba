namespace Emulotl.Switch;

public readonly record struct RendererLayout( int Revision, int Rate, int SampleCount, int BufferCount, int MixCount, int VoiceCount,
	int SinkCount, int EffectCount, int SplitterCount, int DestinationCount )
{
	public const int LastRevision = 15;

	public bool HasSplitters => Revision >= 2;
	public bool HasLoopContext => Revision >= 2;
	public bool HasLongDelay => Revision >= 3;
	public bool HasVoiceFlush => Revision >= 5;
	public bool HasDecodingFlags => Revision >= 5;
	public bool HasFrameCount => Revision >= 5;
	public bool HasFreeSplitterSizes => Revision >= 5;
	public bool KeepsFilterState => Revision >= 6;
	public bool HasPartialMixes => Revision >= 7;
	public bool HasLoopRanges => Revision >= 8;
	public bool HasEffectResults => Revision >= 9;
	public bool HasDeviceChannelOrder => Revision >= 11;
	public bool HasSplitterFilters => Revision >= 12;
	public bool HasVolumeReset => Revision >= 13;
	public bool HasFloatFilters => Revision >= 15;
}
