namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int PrimitiveIdentifier = 0x60;

	private bool ReadStrip()
	{
		const int TriangleStrip = 7;

		if ( _header.OutputTopology != TriangleStrip )
			Miss( $"Geometry output {_header.OutputTopology}" );
		if ( _header.Invocations > 1 )
			Miss( $"Geometry program run {_header.Invocations} times" );
		_shader.StripTriangles = Math.Max( _header.OutputVertices - 2, 1 );
		return _shader.Missing.Count == 0;
	}

	private bool EmitGeometry()
	{
		ShaderInstruction op = _instruction;
		switch ( op.Operation )
		{
			case ShaderOperation.Isberd:
				Write( op.Rd, Register( op.Ra ) );
				return true;
			case ShaderOperation.Out when _shader.Stage == ShaderStage.Geometry:
				if ( op.Has( 39 ) )
					Line( "EMIT()" );
				if ( op.Has( 40 ) )
					Line( "CUT()" );
				return true;
			default:
				return false;
		}
	}

	private string LoadEntry( int offset, string vertex )
	{
		switch ( offset )
		{
			case >= UserStart and < UserEnd:
				int attribute = offset - UserStart >> 4;
				_shader.Inputs[attribute] |= (byte)(1 << (offset >> 2 & 3));
				return $"e{attribute}[{vertex}].{GetComponent( offset )}";
			case >= PositionStart and < UserStart:
				return $"asuint(positions[{vertex}].{GetComponent( offset )})";
			case PrimitiveIdentifier:
				return "primitiveIndex";
			default:
				Miss( $"Entry load 0x{offset:X}" );
				return "0u";
		}
	}
}
