namespace Emulotl.Switch;

public sealed class VideoDecoder
{
	private const int SliceUnit = 1;
	private const int RefreshUnit = 5;
	private const byte Middle = 128;

	private static ReadOnlySpan<byte> UnitStart => [0, 0, 1];

	private readonly SliceDecoder _slices = new();
	private readonly DeblockingFilter _filter = new();
	private MacroblockGrid _grid;

	public void Decode( PictureParameters parameters, VideoPicture target, ReadOnlySpan<byte> stream )
	{
		if ( _grid is null || _grid.Width != parameters.WidthInMacroblocks || _grid.Height != parameters.HeightInMacroblocks )
			_grid = new MacroblockGrid( parameters.WidthInMacroblocks, parameters.HeightInMacroblocks );

		_grid.Clear();
		target.Begin();
		if ( !parameters.HasChroma )
		{
			Array.Fill( target.Planes[1], Middle );
			Array.Fill( target.Planes[2], Middle );
		}

		_slices.Begin( parameters, target, _grid );
		try
		{
			ReadOnlySpan<byte> rest = SkipToUnit( stream );
			while ( !rest.IsEmpty )
			{
				int end = rest.IndexOf( UnitStart );
				ReadOnlySpan<byte> unit = end < 0 ? rest : rest[..end];
				if ( unit.Length > 1 && (unit[0] & 31) is SliceUnit or RefreshUnit )
					_slices.Decode( unit );
				rest = SkipToUnit( rest );
			}
		}
		finally
		{
			_filter.Apply( parameters, target, _grid );
		}
	}

	private static ReadOnlySpan<byte> SkipToUnit( ReadOnlySpan<byte> stream )
	{
		int found = stream.IndexOf( UnitStart );
		return found < 0 ? default : stream[(found + UnitStart.Length)..];
	}
}
