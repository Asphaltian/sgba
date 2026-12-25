using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class Vp9Frame
{
	public const int VectorSize = 16;
	public const int SplitVectorCount = 8;

	private const int MaximumQuantizer = 255;

	private readonly int[] _quantizers = new int[Vp9Parameters.SegmentCount * 4];

	public Vp9Parameters Parameters { get; private set; }
	public byte[] Probabilities { get; } = new byte[Vp9Layout.Probability.Size];
	public uint[] Counts { get; } = new uint[Vp9Layout.Count.Size];
	public byte[] Vectors { get; private set; } = [];
	public byte[] PreviousVectors { get; private set; } = [];
	public byte[] Segments { get; private set; } = [];
	public byte[] PreviousSegments { get; private set; } = [];
	public int[] Cells { get; private set; } = [];
	public Vp9Block[] Blocks { get; private set; } = [];
	public Vp9Vector[] SplitVectors { get; private set; } = [];
	public ushort[] AboveCoefficients { get; private set; } = [];
	public byte[] AbovePartitions { get; private set; } = [];
	public Vp9Reference[] References { get; } = [new Vp9Reference(), new Vp9Reference(), new Vp9Reference()];
	public Vp9LoopFilter LoopFilter { get; } = new();
	public Vp9Picture Target { get; private set; }
	public int Columns { get; private set; }
	public int Rows { get; private set; }
	public int SuperColumns { get; private set; }
	public int SuperRows { get; private set; }

	public int VectorsSize => Columns * Rows * VectorSize;

	public void Begin( Vp9Parameters parameters, Vp9Picture target )
	{
		Parameters = parameters;
		Target = target;
		Resize( target.Width + 7 >> 3, target.Height + 7 >> 3 );
		Array.Clear( Counts );
		Array.Clear( AboveCoefficients );
		Array.Clear( AbovePartitions );
		if ( parameters.IsIntra )
			Array.Clear( Vectors );
		if ( parameters.ResetsSegments )
			Array.Clear( PreviousSegments );

		SetQuantizers();
		LoopFilter.Begin( parameters, Columns, Rows );
	}

	private void Resize( int columns, int rows )
	{
		if ( columns == Columns && rows == Rows )
			return;

		Columns = columns;
		Rows = rows;
		SuperColumns = columns + 7 >> 3;
		SuperRows = rows + 7 >> 3;
		int count = columns * rows;
		Vectors = new byte[count * VectorSize];
		PreviousVectors = new byte[count * VectorSize];
		Segments = new byte[count];
		PreviousSegments = new byte[count];
		Cells = new int[count];
		Blocks = new Vp9Block[count];
		SplitVectors = new Vp9Vector[count * SplitVectorCount];
		AboveCoefficients = new ushort[SuperColumns * Vp9Picture.PlaneCount];
		AbovePartitions = new byte[SuperColumns * 8];
	}

	public void End()
	{
		if ( Parameters.HasSegments )
			(Segments, PreviousSegments) = (PreviousSegments, Segments);
	}

	private void SetQuantizers()
	{
		for ( int segment = 0; segment < Vp9Parameters.SegmentCount; segment++ )
		{
			int index = Parameters.Quantizer;
			if ( Parameters.HasFeature( segment, Vp9SegmentFeatures.Quantizer ) )
				index = Math.Clamp( Parameters.GetFeature( segment, 0 ) + (Parameters.HasAbsoluteSegments ? 0 : index), 0, MaximumQuantizer );

			_quantizers[segment * 4] = Vp9Tables.DcQuantizers[Math.Clamp( index + Parameters.LumaDcDelta, 0, MaximumQuantizer )];
			_quantizers[segment * 4 + 1] = Vp9Tables.AcQuantizers[index];
			_quantizers[segment * 4 + 2] = Vp9Tables.DcQuantizers[Math.Clamp( index + Parameters.ChromaDcDelta, 0, MaximumQuantizer )];
			_quantizers[segment * 4 + 3] = Vp9Tables.AcQuantizers[Math.Clamp( index + Parameters.ChromaAcDelta, 0, MaximumQuantizer )];
		}
	}

	public int GetQuantizer( int segment, bool isChroma, bool isFirst ) => _quantizers[segment * 4 + (isChroma ? 2 : 0) + (isFirst ? 0 : 1)];

	public Vp9Reference GetReference( int reference )
	{
		Vp9Reference result = References[reference - 1];
		if ( result.Picture is null )
			throw new InvalidDataException( "A reference is missing" );
		return result;
	}

	public void WriteVectors( in Vp9Block block, int cell, int width, int height )
	{
		ulong vectors = Join( Pack( block.First ), Pack( block.Second ) );
		ulong references = Join( block.FirstReference, block.SecondReference );
		for ( int y = 0; y < height; y++, cell += Columns )
		{
			Span<byte> line = Vectors.AsSpan( cell * VectorSize, width * VectorSize );
			for ( ; line.Length > 0; line = line[VectorSize..] )
			{
				BinaryPrimitives.WriteUInt64LittleEndian( line, vectors );
				BinaryPrimitives.WriteUInt64LittleEndian( line[sizeof( ulong )..], references );
			}
		}
	}

	private static ulong Join( int first, int second ) => (ulong)(uint)second << 32 | (uint)first;

	private static int Pack( Vp9Vector vector ) => vector.Column << 16 | (ushort)vector.Row;

	private static Vp9Vector Unpack( int value ) => new( (short)value, (short)(value >> 16) );

	public void ReadPreviousVectors( int cell, out Vp9Vector first, out Vp9Vector second, out int firstReference, out int secondReference )
	{
		ReadOnlySpan<byte> entry = PreviousVectors.AsSpan( cell * VectorSize, VectorSize );
		first = Unpack( BinaryPrimitives.ReadInt32LittleEndian( entry ) );
		second = Unpack( BinaryPrimitives.ReadInt32LittleEndian( entry[4..] ) );
		firstReference = BinaryPrimitives.ReadInt32LittleEndian( entry[8..] );
		secondReference = BinaryPrimitives.ReadInt32LittleEndian( entry[12..] );
	}
}
