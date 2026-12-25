namespace Emulotl.Switch;

public sealed class VoiceChannel
{
	public const int DataSize = 112;
	public const int MixCount = 24;

	public readonly float[] Mix = new float[MixCount];
	public readonly float[] PreviousMix = new float[MixCount];
	public readonly float[] LastSamples = new float[MixCount];
	public readonly bool[] Queued = new bool[RendererVoice.BufferCount];
	public readonly float[] History = new float[VoiceResampler.MaximumTaps];
	public readonly Biquad[] Filters = new Biquad[RendererVoice.FilterCount];
	public AdpcmState Adpcm;
	public int Current;
	public int Offset;
	public int LoopCount;
	public float Fraction;
	public uint Consumed;
	public ulong Played;

	public void Update( ReadOnlySpan<byte> data )
	{
		const int MixStart = 4;
		RendererData.ReadSingles( data[MixStart..], Mix );
	}

	public void Reset()
	{
		Array.Clear( LastSamples );
		Array.Clear( Queued );
		Array.Clear( Filters );
		Consumed = 0;
		Current = 0;
		LoopCount = 0;
		Rewind();
		CommitMix();
	}

	public void Rewind()
	{
		Array.Clear( History );
		Adpcm = default;
		Offset = 0;
		Fraction = 0f;
		Played = 0;
	}

	public void CommitMix() => Mix.CopyTo( PreviousMix, 0 );

	public void Skip( int buffer )
	{
		if ( !Queued[buffer] )
			return;

		Queued[buffer] = false;
		Current = (Current + 1) % RendererVoice.BufferCount;
		Consumed++;
	}

	public void Finish( bool isEndOfStream )
	{
		Queued[Current] = false;
		Current = (Current + 1) % RendererVoice.BufferCount;
		LoopCount = 0;
		Consumed++;
		if ( isEndOfStream )
			Played = 0;
	}

	public bool HasQueued()
	{
		foreach ( bool queued in Queued )
		{
			if ( queued )
				return true;
		}

		return false;
	}
}
