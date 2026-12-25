namespace Emulotl.Switch;

public sealed class SplitterDestination( RendererLayout layout )
{
	private const int NoMix = int.MaxValue;
	private const int VolumeStart = 8;
	private const int MixOffset = VolumeStart + VoiceChannel.MixCount * sizeof( float );
	private const int FilterStart = MixOffset + sizeof( int );
	private const int FlagSize = 4;
	private const int FilteredFlagSize = 12;

	public readonly float[] Mix = new float[VoiceChannel.MixCount];
	public readonly float[] PreviousMix = new float[VoiceChannel.MixCount];
	private readonly BiquadSettings[] _settings = new BiquadSettings[RendererVoice.FilterCount];
	private readonly Biquad[] _filters = new Biquad[RendererVoice.FilterCount];
	private readonly bool[] _wasFiltered = new bool[RendererVoice.FilterCount];
	private bool _isUsed;
	private bool _isMixed;

	public int MixId { get; private set; } = NoMix;
	public bool IsConfigured => _isUsed && MixId != NoMix;
	public bool HasFilters => _settings[0].IsEnabled || _settings[1].IsEnabled;

	public static int GetDataSize( RendererLayout layout ) => layout.HasSplitterFilters
		? FindFlags( layout ) + FilteredFlagSize
		: FilterStart + FlagSize;

	private static int FindFlags( RendererLayout layout ) => layout.HasSplitterFilters
		? FilterStart + RendererVoice.FilterCount * BiquadSettings.GetSize( layout.HasFloatFilters )
		: FilterStart;

	public void Update( ReadOnlySpan<byte> data )
	{
		MixId = RendererData.ReadInt32( data, MixOffset );
		RendererData.ReadSingles( data[VolumeStart..], Mix );
		for ( int i = 0; layout.HasSplitterFilters && i < _settings.Length; i++ )
			_settings[i] = BiquadSettings.Read( data[(FilterStart + i * BiquadSettings.GetSize( layout.HasFloatFilters ))..], layout.HasFloatFilters );

		int flags = FindFlags( layout );
		bool isUsed = data[flags] != 0;
		if ( layout.HasVolumeReset ? data[flags + 1] != 0 : isUsed && !_isUsed )
		{
			Mix.CopyTo( PreviousMix, 0 );
			_isMixed = false;
		}

		_isUsed = isUsed;
	}

	public void MarkMixed() => _isMixed = true;

	public void Commit()
	{
		if ( _isUsed && _isMixed )
			Mix.CopyTo( PreviousMix, 0 );
		_isMixed = false;
	}

	public bool IsAudible( int bufferCount ) => Mix.AsSpan( 0, bufferCount ).ContainsAnyExcept( 0f ) || PreviousMix.AsSpan( 0, bufferCount ).ContainsAnyExcept( 0f );

	public void Filter( Span<float> samples )
	{
		for ( int i = 0; i < _settings.Length; i++ )
		{
			if ( !_wasFiltered[i] )
				_filters[i] = default;
			_wasFiltered[i] = _settings[i].IsEnabled;
			if ( _wasFiltered[i] )
				_filters[i].Process( samples, _settings[i] );
		}
	}
}
