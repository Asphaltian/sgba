namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int PlaneImage = 3;

	private bool EmitImage()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.Sust:
				EmitImageStore();
				return true;
			case ShaderOperation.Sured:
				EmitImageAtomic();
				return true;
			default:
				return false;
		}
	}

	private void EmitImageStore()
	{
		if ( _instruction.Has( 52 ) )
			Miss( "Image store by size" );
		else if ( TryFindTexel( out string texel ) )
			Line( $"{texel} = {(_instruction.Has( 20 ) ? Register( _instruction.Rd ) : "0u")};" );
	}

	private void EmitImageAtomic()
	{
		if ( _instruction.Has( 23 ) )
			Miss( "Image atomic by byte" );
		else if ( TryGetAtomic( _instruction.Field( 24, 3 ), _instruction.Field( 20, 3 ), out string function ) && TryFindTexel( out string texel ) )
			EmitAtomic( function, texel, Register( _instruction.Rd ), Declare( "uint", LocalPrefix.ToString() ) );
	}

	private bool TryFindTexel( out string texel )
	{
		texel = null;
		int shape = _instruction.Field( 33, 3 );
		if ( _shader.Stage != ShaderStage.Fragment || shape != PlaneImage )
		{
			Miss( $"Image of shape {shape} in a {_shader.Stage} program" );
			return false;
		}

		_firstSource = _instruction.Ra;
		_secondSource = _instruction.Rc;
		TextureBinding binding = FindBinding( TextureShape.Plane, isHandleFirst: false );
		if ( _shader.Image is { } image && image != binding )
		{
			Miss( "More than one image" );
			return false;
		}

		_shader.Image = binding;
		string x = NextFirst();
		texel = $"{ShaderSource.Image}[uint2( {x}, {NextFirst()} )]";
		return true;
	}
}
