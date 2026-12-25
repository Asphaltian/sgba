using System.Buffers.Binary;

namespace Emulotl.Switch;

public enum Primitive : byte
{
	Points,
	Lines,
	LineLoop,
	LineStrip,
	Triangles,
	TriangleStrip,
	TriangleFan,
	Quads,
	QuadStrip,
	Polygon,
	LinesAdjacency,
	LineStripAdjacency,
	TrianglesAdjacency,
	TriangleStripAdjacency,
	Patches,
	PointList,
}

public ref struct IndexConverter( Span<uint> target )
{
	public const int IndicesPerPoint = 6;

	private readonly Span<uint> _target = target;

	public int Count { get; private set; }
	public uint Minimum { get; private set; } = uint.MaxValue;
	public uint Maximum { get; private set; }

	public static bool IsLine( Primitive primitive )
		=> primitive is Primitive.Lines or Primitive.LineLoop or Primitive.LineStrip or Primitive.LinesAdjacency or Primitive.LineStripAdjacency;

	public static int GetLimit( Primitive primitive, int count ) => primitive switch
	{
		Primitive.Points => count * IndicesPerPoint,
		Primitive.LineLoop or Primitive.LineStrip or Primitive.LineStripAdjacency => count * 2,
		Primitive.TriangleStrip or Primitive.TriangleFan or Primitive.Polygon or Primitive.QuadStrip or Primitive.TriangleStripAdjacency => count * 3,
		Primitive.Quads => count / 4 * 6 + 6,
		_ => count,
	};

	public void AddSequence( Primitive primitive, int count )
	{
		Span<uint> run = count <= 256 ? stackalloc uint[count] : new uint[count];
		for ( int i = 0; i < count; i++ )
			run[i] = (uint)i;
		AddRun( primitive, run );
	}

	public void Add( Primitive primitive, ReadOnlySpan<uint> indices, bool hasRestart, uint restart )
	{
		if ( !hasRestart )
		{
			AddRun( primitive, indices );
			return;
		}

		while ( indices.Length > 0 )
		{
			int end = indices.IndexOf( restart );
			AddRun( primitive, end < 0 ? indices : indices[..end] );
			indices = end < 0 ? [] : indices[(end + 1)..];
		}
	}

	public static void Widen( ReadOnlySpan<byte> source, int size, Span<uint> target )
	{
		for ( int i = 0; i < target.Length; i++ )
		{
			target[i] = size switch
			{
				1 => source[i],
				2 => BinaryPrimitives.ReadUInt16LittleEndian( source[(i * 2)..] ),
				_ => BinaryPrimitives.ReadUInt32LittleEndian( source[(i * 4)..] ),
			};
		}
	}

	private void AddRun( Primitive primitive, scoped ReadOnlySpan<uint> run )
	{
		switch ( primitive )
		{
			case Primitive.Points:
				foreach ( uint index in run )
					AddPoint( index );
				break;
			case Primitive.PointList:
				AddList( run );
				break;
			case Primitive.Lines:
				AddList( run[..(run.Length & ~1)] );
				break;
			case Primitive.Triangles:
				AddList( run[..(run.Length / 3 * 3)] );
				break;
			case Primitive.LineStrip:
			case Primitive.LineLoop:
				for ( int i = 1; i < run.Length; i++ )
					AddLine( run[i - 1], run[i] );
				if ( primitive == Primitive.LineLoop && run.Length > 2 )
					AddLine( run[^1], run[0] );
				break;
			case Primitive.TriangleStrip:
				for ( int i = 2; i < run.Length; i++ )
				{
					if ( (i & 1) == 0 )
						AddTriangle( run[i - 2], run[i - 1], run[i] );
					else
						AddTriangle( run[i - 1], run[i - 2], run[i] );
				}

				break;
			case Primitive.TriangleFan:
			case Primitive.Polygon:
				for ( int i = 2; i < run.Length; i++ )
					AddTriangle( run[0], run[i - 1], run[i] );
				break;
			case Primitive.Quads:
				for ( int i = 3; i < run.Length; i += 4 )
				{
					AddTriangle( run[i - 3], run[i - 2], run[i - 1] );
					AddTriangle( run[i - 3], run[i - 1], run[i] );
				}

				break;
			case Primitive.QuadStrip:
				for ( int i = 3; i < run.Length; i += 2 )
				{
					AddTriangle( run[i - 3], run[i - 2], run[i] );
					AddTriangle( run[i - 3], run[i], run[i - 1] );
				}

				break;
			case Primitive.LinesAdjacency:
				for ( int i = 3; i < run.Length; i += 4 )
					AddLine( run[i - 2], run[i - 1] );
				break;
			case Primitive.LineStripAdjacency:
				for ( int i = 3; i < run.Length; i++ )
					AddLine( run[i - 2], run[i - 1] );
				break;
			case Primitive.TrianglesAdjacency:
				for ( int i = 5; i < run.Length; i += 6 )
					AddTriangle( run[i - 5], run[i - 3], run[i - 1] );
				break;
			case Primitive.TriangleStripAdjacency:
				for ( int i = 4; i < run.Length; i += 2 )
				{
					if ( (i & 2) == 0 )
						AddTriangle( run[i - 4], run[i - 2], run[i] );
					else
						AddTriangle( run[i - 2], run[i - 4], run[i] );
				}

				break;
		}
	}

	private void AddList( scoped ReadOnlySpan<uint> run )
	{
		foreach ( uint index in run )
			Add( index );
	}

	private void AddPoint( uint index )
	{
		ReadOnlySpan<byte> corners = [0, 1, 2, 2, 1, 3];
		foreach ( byte corner in corners )
			_target[Count++] = index << 2 | corner;
		Include( index );
	}

	private void AddLine( uint first, uint second )
	{
		Add( first );
		Add( second );
	}

	private void AddTriangle( uint first, uint second, uint third )
	{
		Add( first );
		Add( second );
		Add( third );
	}

	private void Add( uint index )
	{
		_target[Count++] = index;
		Include( index );
	}

	private void Include( uint index )
	{
		Minimum = Math.Min( Minimum, index );
		Maximum = Math.Max( Maximum, index );
	}
}
