using System.IO;

namespace Emulotl.Switch;

public enum SliceKind
{
	Forward,
	Bidirectional,
	Intra,
}

public readonly record struct PredictionWeight( int Scale, int Offset );

public sealed class SliceHeader
{
	private const int MaxReferences = 32;
	private const int InstantRefreshUnit = 5;
	private const long GroupRank = 1L << 40;

	public readonly List<PictureReference>[] Lists = [new(), new()];
	public readonly PredictionWeight[,,] Weights = new PredictionWeight[2, MaxReferences, 3];

	public SliceKind Kind;
	public int FirstMacroblock;
	public bool IsDirectSpatial;
	public int ContextSet;
	public int Quantizer;
	public int DeblockingMode;
	public int AlphaOffset;
	public int BetaOffset;
	public int LumaWeightBits;
	public int ChromaWeightBits;
	public bool HasWeights;

	public void Read( BitReader reader, PictureParameters picture )
	{
		int unit = reader.Read( 8 );
		bool isReference = (unit >> 5 & 3) != 0;
		bool isRefresh = (unit & 31) == InstantRefreshUnit;

		FirstMacroblock = reader.ReadUnsigned();
		int type = reader.ReadUnsigned() % 5;
		if ( type > 2 )
			throw new InvalidDataException( "Switching slices are not supported" );
		Kind = (SliceKind)type;

		reader.ReadUnsigned();
		int frameNumber = reader.Read( picture.FrameNumberBits );
		if ( isRefresh )
			reader.ReadUnsigned();
		if ( picture.OrderType == 0 )
		{
			reader.Read( picture.OrderBits );
			if ( picture.IsOrderPresent )
				reader.ReadSigned();
		}
		else if ( picture.OrderType == 1 && !picture.IsDeltaOrderZero )
		{
			reader.ReadSigned();
			if ( picture.IsOrderPresent )
				reader.ReadSigned();
		}

		if ( picture.HasRedundantCount )
			reader.ReadUnsigned();
		if ( Kind == SliceKind.Bidirectional )
			IsDirectSpatial = reader.ReadFlag();

		Lists[0].Clear();
		Lists[1].Clear();
		HasWeights = false;
		if ( Kind != SliceKind.Intra )
			ReadLists( reader, picture, frameNumber );
		if ( isReference )
			SkipMarking( reader, isRefresh );

		ContextSet = picture.IsCabac && Kind != SliceKind.Intra ? reader.ReadUnsigned() + 1 : 0;
		if ( ContextSet > 3 )
			throw new InvalidDataException( "Invalid context set" );

		Quantizer = picture.InitialQuantizer + reader.ReadSigned();
		DeblockingMode = 0;
		AlphaOffset = 0;
		BetaOffset = 0;
		if ( picture.IsDeblockingControlled )
		{
			DeblockingMode = reader.ReadUnsigned();
			if ( DeblockingMode != 1 )
			{
				AlphaOffset = reader.ReadSigned() * 2;
				BetaOffset = reader.ReadSigned() * 2;
			}
		}
	}

	private void ReadLists( BitReader reader, PictureParameters picture, int frameNumber )
	{
		int listCount = Kind == SliceKind.Bidirectional ? 2 : 1;
		int first = picture.ReferenceCounts[0];
		int second = picture.ReferenceCounts[1];
		if ( reader.ReadFlag() )
		{
			first = reader.ReadUnsigned() + 1;
			if ( listCount == 2 )
				second = reader.ReadUnsigned() + 1;
		}

		if ( first > MaxReferences || second > MaxReferences )
			throw new InvalidDataException( "Too many reference pictures" );

		int maxFrameNumber = 1 << picture.FrameNumberBits;
		FillLists( picture, frameNumber, maxFrameNumber );
		for ( int list = 0; list < listCount; list++ )
		{
			int count = list == 0 ? first : second;
			Resize( Lists[list], count );
			if ( reader.ReadFlag() )
				Reorder( reader, picture, Lists[list], count, frameNumber, maxFrameNumber );
		}

		if ( Kind == SliceKind.Forward ? picture.IsWeighted : picture.BiWeighting == 1 )
			ReadWeights( reader, picture, listCount );
	}

	private void FillLists( PictureParameters picture, int frameNumber, int maxFrameNumber )
	{
		for ( int list = 0; list < (Kind == SliceKind.Bidirectional ? 2 : 1); list++ )
		{
			foreach ( PictureReference reference in picture.References )
			{
				long rank = GetRank( reference, list, picture.Order, frameNumber, maxFrameNumber );
				int position = Lists[list].Count;
				while ( position > 0 && GetRank( Lists[list][position - 1], list, picture.Order, frameNumber, maxFrameNumber ) > rank )
					position--;
				Lists[list].Insert( position, reference );
			}
		}

		if ( Lists[1].Count > 1 && Lists[0].SequenceEqual( Lists[1] ) )
			(Lists[1][0], Lists[1][1]) = (Lists[1][1], Lists[1][0]);
	}

	private long GetRank( PictureReference reference, int list, int order, int frameNumber, int maxFrameNumber )
	{
		if ( reference.IsLongTerm )
			return 2 * GroupRank + reference.FrameNumber;
		if ( Kind == SliceKind.Forward )
			return -GetPictureNumber( reference, frameNumber, maxFrameNumber );

		bool isEarlier = list == 0 ? reference.Order < order : reference.Order <= order;
		return (isEarlier == (list == 0) ? 0 : GroupRank) + (isEarlier ? -(long)reference.Order : reference.Order);
	}

	private static int GetPictureNumber( PictureReference reference, int frameNumber, int maxFrameNumber )
		=> reference.FrameNumber > frameNumber ? reference.FrameNumber - maxFrameNumber : reference.FrameNumber;

	private static void Resize( List<PictureReference> list, int count )
	{
		if ( list.Count > count )
			list.RemoveRange( count, list.Count - count );
		while ( list.Count < count )
			list.Add( list.Count > 0 ? list[0] : default );
	}

	private static void Reorder( BitReader reader, PictureParameters picture, List<PictureReference> list, int count, int frameNumber, int maxFrameNumber )
	{
		int predicted = frameNumber;
		int position = 0;
		while ( true )
		{
			int operation = reader.ReadUnsigned();
			if ( operation == 3 )
				return;
			if ( operation > 3 || position >= count )
				throw new InvalidDataException( "Invalid reference picture order" );

			int value = reader.ReadUnsigned();
			bool isLongTerm = operation == 2;
			int number = value;
			if ( !isLongTerm )
			{
				predicted += operation == 0 ? -(value + 1) : value + 1;
				predicted = (predicted % maxFrameNumber + maxFrameNumber) % maxFrameNumber;
				number = predicted > frameNumber ? predicted - maxFrameNumber : predicted;
			}

			foreach ( PictureReference reference in picture.References )
			{
				if ( reference.IsLongTerm != isLongTerm || (isLongTerm ? reference.FrameNumber : GetPictureNumber( reference, frameNumber, maxFrameNumber )) != number )
					continue;

				list.Insert( position, reference );
				int duplicate = position + 1;
				while ( duplicate < count && list[duplicate].Picture != reference.Picture )
					duplicate++;
				list.RemoveAt( duplicate );
				break;
			}

			position++;
		}
	}

	private void ReadWeights( BitReader reader, PictureParameters picture, int listCount )
	{
		HasWeights = true;
		LumaWeightBits = reader.ReadUnsigned();
		ChromaWeightBits = picture.HasChroma ? reader.ReadUnsigned() : 0;
		if ( LumaWeightBits > 7 || ChromaWeightBits > 7 )
			throw new InvalidDataException( "Invalid prediction weights" );

		for ( int list = 0; list < listCount; list++ )
		{
			for ( int i = 0; i < Lists[list].Count; i++ )
			{
				Weights[list, i, 0] = reader.ReadFlag() ? ReadWeight( reader ) : new PredictionWeight( 1 << LumaWeightBits, 0 );
				bool hasChroma = picture.HasChroma && reader.ReadFlag();
				for ( int plane = 1; plane < 3; plane++ )
					Weights[list, i, plane] = hasChroma ? ReadWeight( reader ) : new PredictionWeight( 1 << ChromaWeightBits, 0 );
			}
		}
	}

	private static PredictionWeight ReadWeight( BitReader reader )
	{
		int scale = reader.ReadSigned();
		return new PredictionWeight( scale, reader.ReadSigned() );
	}

	private static void SkipMarking( BitReader reader, bool isRefresh )
	{
		if ( isRefresh )
		{
			reader.Read( 2 );
			return;
		}

		if ( !reader.ReadFlag() )
			return;

		while ( true )
		{
			int operation = reader.ReadUnsigned();
			if ( operation == 0 )
				return;
			if ( operation > 6 )
				throw new InvalidDataException( "Invalid reference marking" );
			if ( operation != 5 )
				reader.ReadUnsigned();
			if ( operation == 3 )
				reader.ReadUnsigned();
		}
	}
}
