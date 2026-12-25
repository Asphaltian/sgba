namespace Emulotl.Switch;

public sealed class FilterEffect( GuestMemory memory, RendererLayout layout ) : RendererEffect( memory, EffectKind.Filter )
{
	private const int ListSize = 6;
	private const int CoefficientStart = ListSize * 2;
	private const int FloatCoefficientStart = CoefficientStart + sizeof( int );
	private const int ChannelCountOffset = 22;
	private const int FloatChannelCountOffset = 36;

	private readonly Biquad[] _filters = new Biquad[ListSize];

	private int CountOffset => layout.HasFloatFilters ? FloatChannelCountOffset : ChannelCountOffset;
	protected override int StatusOffset => CountOffset + 1;

	protected override void Apply( MixBuffers buffers )
	{
		int channels = Math.Min( (int)Settings[CountOffset], ListSize );
		int coefficients = layout.HasFloatFilters ? FloatCoefficientStart : CoefficientStart;
		BiquadSettings settings = new( true, Settings.AsSpan( coefficients ), layout.HasFloatFilters );
		if ( IsEnabled )
			ResetFilters( TakeChange() );

		for ( int i = 0; i < channels; i++ )
		{
			float[] target = buffers[Settings[ListSize + i]];
			Copy( buffers[Settings[i]], target );
			if ( IsEnabled )
				_filters[i].Process( target, settings );
		}
	}

	private void ResetFilters( Change change )
	{
		if ( change == Change.Created || change == Change.Changed && !layout.KeepsFilterState )
			Array.Clear( _filters );
	}
}
