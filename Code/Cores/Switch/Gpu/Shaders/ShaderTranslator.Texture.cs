namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private enum LevelMode : byte
	{
		Implicit,
		Zero,
		Bias,
		Explicit,
	}

	private ref struct Sample
	{
		public TextureBinding Binding;
		public LevelMode Mode;
		public string X;
		public string Y;
		public string Z;
		public string Layer;
		public string Level;
		public string Reference;
		public string Offset;
		public string Index;
		public string GradientX;
		public string GradientY;
		public int GatherComponent;
		public bool IsGather;
		public bool IsFetch;
	}

	private static readonly byte[] _shortMasks = { 1, 2, 4, 8, 3, 9, 10, 12 };
	private static readonly byte[] _longMasks = { 7, 11, 13, 14, 15, 0, 0, 0 };

	private ShaderBlock _block;
	private int _firstSource;
	private int _secondSource;

	private bool EmitTexture()
	{
		ShaderInstruction op = _instruction;
		_firstSource = op.Ra;
		_secondSource = op.Rb;
		switch ( op.Operation )
		{
			case ShaderOperation.Tex:
				EmitSample( false );
				return true;
			case ShaderOperation.Tld:
				EmitSample( true );
				return true;
			case ShaderOperation.Tld4:
				EmitGather();
				return true;
			case ShaderOperation.Txd:
				EmitGradientSample();
				return true;
			case ShaderOperation.Texs:
				EmitShortSample();
				return true;
			case ShaderOperation.Tlds:
				EmitShortFetch();
				return true;
			case ShaderOperation.Tld4s:
				EmitShortGather();
				return true;
			case ShaderOperation.Tmml:
				EmitLevelQuery();
				return true;
			case ShaderOperation.Txq:
				EmitQuery();
				return true;
			default:
				return false;
		}
	}

	private string NextFirst() => Register( _firstSource >= ShaderInstruction.ZeroRegister ? _firstSource : _firstSource++ );

	private string NextSecond() => Register( _secondSource >= ShaderInstruction.ZeroRegister ? _secondSource : _secondSource++ );

	private static bool IsLayered( TextureShape shape ) => shape is TextureShape.LineArray or TextureShape.PlaneArray or TextureShape.VolumeArray or TextureShape.CubeArray;

	private static int CountCoordinates( TextureShape shape ) => shape switch
	{
		TextureShape.Line or TextureShape.LineArray => 1,
		TextureShape.Plane or TextureShape.PlaneArray => 2,
		_ => 3,
	};

	private TextureBinding GetBinding( TextureShape shape ) => new( new UniformSource( UniformSource.None.Slot, _instruction.Field( 36, 13 ) ), UniformSource.None, shape );

	private TextureBinding FindBinding( TextureShape shape, bool isHandleFirst )
	{
		if ( _instruction.Form != OperandForm.Bindless )
			return GetBinding( shape );

		int register = isHandleFirst ? _firstSource : _secondSource;
		if ( isHandleFirst )
			NextFirst();
		else
			NextSecond();

		int index = _block.Instructions.IndexOf( _instruction );
		if ( TryFindHandle( _block, index, register, out TextureBinding binding ) )
			return binding with { Shape = shape };

		Miss( "Texture handle from a register" );
		return new TextureBinding( new UniformSource( 0, 0 ), UniformSource.None, shape );
	}

	private bool TryFindHandle( ShaderBlock block, int index, int register, out TextureBinding binding )
	{
		binding = default;
		if ( !TryFindDefinition( ref block, ref index, register, out ShaderInstruction definition ) )
			return false;

		if ( TryGetUniform( definition, out UniformSource source ) )
		{
			binding = new TextureBinding( source, UniformSource.None, default );
			return true;
		}

		const int Or = 1;
		bool isCombined = definition.Operation == ShaderOperation.Lop && definition.Field( 41, 2 ) == Or && definition.Form is OperandForm.Register or OperandForm.Uniform;
		if ( !isCombined || !TryFindSource( block, index, definition.Ra, out UniformSource texture ) )
			return false;

		UniformSource sampler = new( definition.Field( 34, 5 ), definition.Field( 20, 14 ) );
		if ( definition.Form == OperandForm.Register && !TryFindSource( block, index, definition.Rb, out sampler ) )
			return false;

		binding = new TextureBinding( texture, sampler, default );
		return true;
	}

	private bool TryFindSource( ShaderBlock block, int index, int register, out UniformSource source )
	{
		source = default;
		return TryFindDefinition( ref block, ref index, register, out ShaderInstruction definition ) && TryGetUniform( definition, out source );
	}

	private static bool TryGetUniform( in ShaderInstruction definition, out UniformSource source )
	{
		source = default;
		if ( definition.Operation == ShaderOperation.Mov && definition.Form == OperandForm.Uniform )
			source = new UniformSource( definition.Field( 34, 5 ), definition.Field( 20, 14 ) );
		else if ( definition.Operation == ShaderOperation.Ldc && definition.Ra == ShaderInstruction.ZeroRegister )
			source = new UniformSource( definition.Field( 36, 5 ), definition.Field( 20, 16 ) >> 2 );
		else
			return false;
		return true;
	}

	private bool TryFindDefinition( ref ShaderBlock block, ref int index, int register, out ShaderInstruction definition )
	{
		bool isSameCondition = block == _block;
		while ( true )
		{
			while ( --index >= 0 )
			{
				definition = block.Instructions[index];
				isSameCondition &= !WritesPredicate( definition.Operation );
				bool isRun = !definition.IsConditional
					|| isSameCondition && definition.Predicate == _instruction.Predicate && definition.IsPredicateInverted == _instruction.IsPredicateInverted;
				if ( definition.Rd == register && isRun && definition.WritesRegister )
					return true;
			}

			isSameCondition = false;
			if ( block.Dominator is null )
			{
				definition = default;
				return false;
			}

			block = block.Dominator;
			index = block.Instructions.Count;
		}
	}

	private static bool WritesPredicate( ShaderOperation operation ) => operation
		is ShaderOperation.Fsetp or ShaderOperation.Isetp or ShaderOperation.Psetp or ShaderOperation.Csetp or ShaderOperation.Hsetp2 or ShaderOperation.Dsetp
		or ShaderOperation.Vsetp or ShaderOperation.R2p or ShaderOperation.Lop or ShaderOperation.Lop3;

	private void ReadCoordinates( ref Sample sample )
	{
		int count = CountCoordinates( sample.Binding.Shape );
		sample.X = NextFirst();
		sample.Y = count > 1 ? NextFirst() : "0u";
		sample.Z = count > 2 ? NextFirst() : "0u";
	}

	private static string UnpackOffset( string value, int count, int start, int stride, int size )
	{
		string first = $"int(ExtractSigned({value}, {start}u, {size}u))";
		string second = count > 1 ? $"int(ExtractSigned({value}, {start + stride}u, {size}u))" : "0";
		return count > 2 ? $"int3({first}, {second}, int(ExtractSigned({value}, {start + stride * 2}u, {size}u)))" : $"int2({first}, {second})";
	}

	private void EmitSample( bool isFetch )
	{
		ShaderInstruction op = _instruction;
		bool isBindless = op.Form == OperandForm.Bindless;
		TextureShape shape = (TextureShape)op.Field( 28, 3 );
		int mode = isFetch ? op.Has( 55 ) ? 3 : 1 : op.Field( isBindless ? 37 : 55, 3 );
		bool hasOffset = op.Has( isFetch ? 35 : isBindless ? 36 : 54 );

		Sample sample = new() { IsFetch = isFetch };
		if ( IsLayered( shape ) )
			sample.Layer = NextFirst();
		sample.Binding = FindBinding( shape, isHandleFirst: false );
		ReadCoordinates( ref sample );
		sample.Mode = mode switch
		{
			0 => LevelMode.Implicit,
			1 => LevelMode.Zero,
			2 or 6 => LevelMode.Bias,
			_ => LevelMode.Explicit,
		};
		if ( mode > 1 )
			sample.Level = NextSecond();
		if ( hasOffset )
			sample.Offset = UnpackOffset( NextSecond(), CountCoordinates( shape ), 0, 4, 4 );
		if ( op.Has( 50 ) )
		{
			if ( isFetch )
				sample.Index = NextSecond();
			else
				sample.Reference = NextSecond();
		}

		WriteSample( sample, op.Field( 31, 4 ) );
	}

	private void EmitGather()
	{
		const int FourOffsets = 2;

		ShaderInstruction op = _instruction;
		bool isBindless = op.Form == OperandForm.Bindless;
		TextureShape shape = (TextureShape)op.Field( 28, 3 );
		int offset = op.Field( isBindless ? 36 : 54, 2 );

		Sample sample = new() { IsGather = true, GatherComponent = op.Field( isBindless ? 38 : 56, 2 ) };
		if ( IsLayered( shape ) )
			sample.Layer = NextFirst();
		sample.Binding = FindBinding( shape, isHandleFirst: false );
		ReadCoordinates( ref sample );
		if ( offset == FourOffsets )
			Miss( "Gather with four offsets" );
		if ( offset != 0 )
			sample.Offset = UnpackOffset( NextSecond(), CountCoordinates( shape ), 0, 8, 6 );
		if ( offset == FourOffsets )
			NextSecond();
		if ( op.Has( 50 ) )
			sample.Reference = NextSecond();
		WriteSample( sample, op.Field( 31, 4 ) );
	}

	private void EmitGradientSample()
	{
		ShaderInstruction op = _instruction;
		TextureShape shape = (TextureShape)op.Field( 28, 3 );
		Sample sample = new() { Binding = FindBinding( shape, isHandleFirst: true ) };
		ReadCoordinates( ref sample );

		int count = CountCoordinates( shape );
		string parameters = NextFirst();
		if ( IsLayered( shape ) )
			sample.Layer = $"({parameters} & 0xFFFFu)";
		if ( op.Has( 35 ) )
			sample.Offset = UnpackOffset( parameters, count, 16, 4, 4 );

		string[] x = { "0.0", "0.0", "0.0" };
		string[] y = { "0.0", "0.0", "0.0" };
		for ( int i = 0; i < count; i++ )
		{
			x[i] = AsFloat( NextSecond() );
			y[i] = AsFloat( NextSecond() );
		}

		sample.GradientX = count > 2 ? $"float3({x[0]}, {x[1]}, {x[2]})" : $"float2({x[0]}, {x[1]})";
		sample.GradientY = count > 2 ? $"float3({y[0]}, {y[1]}, {y[2]})" : $"float2({y[0]}, {y[1]})";
		WriteSample( sample, op.Field( 31, 4 ) );
	}

	private void EmitShortSample()
	{
		int target = _instruction.Field( 53, 4 );
		TextureShape shape = target switch
		{
			0 => TextureShape.Line,
			7 or 8 or 9 => TextureShape.PlaneArray,
			10 or 11 => TextureShape.Volume,
			12 or 13 => TextureShape.Cube,
			_ => TextureShape.Plane,
		};

		Sample sample = new()
		{
			Binding = GetBinding( shape ),
			Mode = target switch
			{
				1 or 4 or 7 or 10 or 12 => LevelMode.Implicit,
				3 or 5 or 13 => LevelMode.Explicit,
				_ => LevelMode.Zero,
			},
			Y = "0u",
			Z = "0u",
		};

		if ( target > 13 )
		{
			Miss( $"Texs {target}" );
			return;
		}

		bool hasReference = target is 4 or 5 or 6 or 9;
		if ( shape == TextureShape.PlaneArray )
			sample.Layer = NextFirst();
		sample.X = NextFirst();
		switch ( target )
		{
			case 0:
				break;
			case 1 or 2 or 7 or 8 or 9:
				sample.Y = NextSecond();
				break;
			default:
				sample.Y = NextFirst();
				break;
		}

		if ( shape is TextureShape.Volume or TextureShape.Cube )
			sample.Z = NextSecond();
		if ( sample.Mode == LevelMode.Explicit )
			sample.Level = NextSecond();
		if ( hasReference )
			sample.Reference = NextSecond();
		WriteShortSample( sample, _instruction.Field( 50, 3 ) );
	}

	private void EmitShortFetch()
	{
		const int Multisample = 6;

		int target = _instruction.Field( 53, 4 );
		TextureShape shape = target switch
		{
			0 or 1 => TextureShape.Line,
			7 => TextureShape.Volume,
			8 => TextureShape.PlaneArray,
			_ => TextureShape.Plane,
		};

		Sample sample = new()
		{
			Binding = GetBinding( shape ),
			IsFetch = true,
			Mode = target is 1 or 5 or 12 ? LevelMode.Explicit : LevelMode.Zero,
			Y = "0u",
			Z = "0u",
		};

		switch ( target )
		{
			case 0 or 1:
				sample.X = NextFirst();
				break;
			case 2:
				sample.X = NextFirst();
				sample.Y = NextSecond();
				break;
			case 4 or 5 or 6 or 12:
				sample.X = NextFirst();
				sample.Y = NextFirst();
				break;
			case 7:
				sample.X = NextFirst();
				sample.Y = NextFirst();
				sample.Z = NextSecond();
				break;
			case 8:
				sample.X = NextSecond();
				sample.Y = NextSecond();
				sample.Layer = NextFirst();
				break;
			default:
				Miss( $"Tlds {target}" );
				return;
		}

		if ( target == Multisample )
			sample.Index = NextSecond();
		if ( sample.Mode == LevelMode.Explicit )
			sample.Level = NextSecond();
		if ( target is 4 or 12 )
			sample.Offset = UnpackOffset( NextSecond(), CountCoordinates( shape ), 0, 4, 4 );
		WriteShortSample( sample, _instruction.Field( 50, 3 ) );
	}

	private void EmitShortGather()
	{
		const int AllComponents = 4;

		ShaderInstruction op = _instruction;
		Sample sample = new()
		{
			Binding = GetBinding( TextureShape.Plane ),
			IsGather = true,
			GatherComponent = op.Field( 52, 2 ),
			Z = "0u",
			X = NextFirst(),
			Y = op.Has( 50 ) || op.Has( 51 ) ? NextFirst() : NextSecond(),
		};
		if ( op.Has( 51 ) )
			sample.Offset = UnpackOffset( NextSecond(), 2, 0, 8, 6 );
		if ( op.Has( 50 ) )
			sample.Reference = NextSecond();
		WriteShortSample( sample, AllComponents );
	}

	private string BindTexture( in TextureBinding binding )
	{
		int index = _shader.Textures.IndexOf( binding );
		if ( index < 0 )
		{
			index = _shader.Textures.Count;
			_shader.Textures.Add( binding );
		}

		return $"t{index}";
	}

	private static string GetHostTexture( TextureShape shape, string name ) => shape switch
	{
		TextureShape.LineArray or TextureShape.PlaneArray => $"Bindless::GetTexture2DArray( int({name}.x) )",
		TextureShape.Volume or TextureShape.VolumeArray => $"Bindless::GetTexture3D( int({name}.x) )",
		TextureShape.Cube => $"Bindless::GetTextureCube( int({name}.x) )",
		TextureShape.CubeArray => $"Bindless::GetTextureCubeArray( int({name}.x) )",
		_ => $"Bindless::GetTexture2D( int({name}.x) )",
	};

	private string GetSampleText( in Sample sample )
	{
		TextureShape shape = sample.Binding.Shape;
		string name = BindTexture( sample.Binding );
		string texture = GetHostTexture( shape, name );
		string sampler = $"Bindless::GetSamplerNonUniform( int({name}.y & 0xFFFu) )";
		bool isDeep = CountCoordinates( shape ) > 2;
		string offset = sample.Offset is null || shape is TextureShape.Cube or TextureShape.CubeArray ? null : sample.Offset;

		if ( sample.IsFetch )
		{
			_shader.FixedLevels.Add( _shader.Textures.IndexOf( sample.Binding ) );
			string level = sample.Mode == LevelMode.Explicit ? AsSigned( sample.Level ) : "0";
			string position = isDeep
				? $"int3({AsSigned( sample.X )}, {AsSigned( sample.Y )}, {AsSigned( sample.Z )})"
				: $"int2({AsSigned( sample.X )}, {AsSigned( sample.Y )})";
			if ( offset is not null )
				position = $"({position} + {offset})";
			if ( sample.Index is not null )
				position = $"SelectSample( {position}, {sample.Index}, {name}.y )";
			position = sample.Layer is null ? $"{position}, {level}" : $"{position}, {AsSigned( sample.Layer )}, {level}";
			return $"Swizzle( {texture}.Load( {(isDeep || sample.Layer is not null ? "int4" : "int3")}({position}) ), {name}.y )";
		}

		bool isImplicit = _shader.Stage == ShaderStage.Fragment && sample.GradientX is null && !sample.IsGather && sample.Mode is LevelMode.Implicit or LevelMode.Bias;
		string coordinates = isDeep
			? $"float3({AsFloat( sample.X )}, {AsFloat( sample.Y )}, {AsFloat( sample.Z )})"
			: $"float2({AsFloat( sample.X )}, {AsFloat( sample.Y )})";
		string selected = sample.Mode == LevelMode.Explicit ? AsFloat( sample.Level ) : "0.0";
		if ( offset is not null )
			coordinates = $"Shift( {texture}, {coordinates}, {offset}, {selected} )";
		if ( sample.Layer is not null )
			coordinates = shape == TextureShape.CubeArray ? $"float4({coordinates}, float({sample.Layer}))" : $"float3({coordinates}, float({sample.Layer}))";

		if ( sample.Reference is not null )
		{
			string function = sample.IsGather ? "GatherCompare" : "Compare";
			return $"{function}( {texture}, {sampler}, {coordinates}, {AsFloat( sample.Reference )}, {name}.y )";
		}

		if ( sample.IsGather )
			return $"GatherComponent( {texture}, {sampler}, {coordinates}, {sample.GatherComponent}u, {name}.y )";

		string call = sample.GradientX is not null ? $"SampleGrad( {sampler}, {coordinates}, {sample.GradientX}, {sample.GradientY} )"
			: !isImplicit ? $"SampleLevel( {sampler}, {coordinates}, {selected} )"
			: sample.Mode == LevelMode.Bias ? $"SampleBias( {sampler}, {coordinates}, {AsFloat( sample.Level )} )"
			: $"Sample( {sampler}, {coordinates} )";
		return $"Swizzle( {texture}.{call}, {name}.y )";
	}

	private void WriteSample( in Sample sample, int mask )
	{
		if ( _instruction.Rd == ShaderInstruction.ZeroRegister )
			return;

		string name = Temporary( "float4", GetSampleText( sample ) );
		int register = _instruction.Rd;
		for ( int i = 0; i < Components.Length; i++ )
		{
			if ( (mask >> i & 1) != 0 )
				Write( register++, $"asuint({name}.{Components[i]})" );
		}
	}

	private void WriteShortSample( in Sample sample, int mask )
	{
		ShaderInstruction op = _instruction;
		int second = op.Field( 28, 8 );
		int components = second == ShaderInstruction.ZeroRegister ? _shortMasks[mask] : _longMasks[mask];
		string name = Temporary( "float4", GetSampleText( sample ) );
		string[] values = { "0.0", "0.0", "0.0", "0.0" };
		int count = 0;
		for ( int i = 0; i < Components.Length; i++ )
		{
			if ( (components >> i & 1) != 0 )
				values[count++] = $"{name}.{Components[i]}";
		}

		if ( op.Form == OperandForm.Half )
		{
			Write( op.Rd, $"PackHalves(float2({values[0]}, {values[1]}))" );
			Write( second, $"PackHalves(float2({values[2]}, {values[3]}))" );
			return;
		}

		for ( int i = 0; i < count; i++ )
		{
			int register = i < 2 ? op.Rd : second;
			Write( register == ShaderInstruction.ZeroRegister ? register : register + (i & 1), $"asuint({values[i]})" );
		}
	}

	private void EmitLevelQuery()
	{
		ShaderInstruction op = _instruction;
		TextureShape shape = (TextureShape)op.Field( 28, 3 );
		Sample sample = new() { Binding = FindBinding( shape, isHandleFirst: false ) };
		if ( IsLayered( shape ) )
			NextFirst();
		ReadCoordinates( ref sample );

		string texture = BindTexture( sample.Binding );
		string host = GetHostTexture( shape, texture );
		string sampler = $"Bindless::GetSamplerNonUniform( int({texture}.y & 0xFFFu) )";
		string coordinates = CountCoordinates( shape ) > 2
			? $"float3({AsFloat( sample.X )}, {AsFloat( sample.Y )}, {AsFloat( sample.Z )})"
			: $"float2({AsFloat( sample.X )}, {AsFloat( sample.Y )})";
		string clamped = Temporary( "uint", $"uint(int({host}.CalculateLevelOfDetail( {sampler}, {coordinates} ) * 256.0))" );
		string unclamped = Temporary( "uint", $"uint(int({host}.CalculateLevelOfDetailUnclamped( {sampler}, {coordinates} ) * 256.0))" );

		int register = op.Rd;
		string[] values = { unclamped, clamped, "0u", "0u" };
		for ( int i = 0; i < values.Length; i++ )
		{
			if ( op.Has( 31 + i ) )
				Write( register++, values[i] );
		}
	}

	private void EmitQuery()
	{
		const int Dimensions = 1;

		ShaderInstruction op = _instruction;
		int query = op.Field( 22, 6 );
		if ( query != Dimensions )
		{
			Miss( $"Txq {query}" );
			return;
		}

		TextureShape shape = op.Has( 33 ) ? TextureShape.Volume : TextureShape.Plane;
		TextureBinding binding = FindBinding( shape, isHandleFirst: true );
		if ( op.Form != OperandForm.Bindless && _shader.Textures.FindIndex( texture => texture.Texture == binding.Texture ) is >= 0 and int index )
			binding = _shader.Textures[index];

		string level = NextFirst();
		string name = Temporary( "uint4", $"CountPixels( QuerySize( {GetHostTexture( binding.Shape, BindTexture( binding ) )}, {level} ), {BindTexture( binding )}.y )" );
		_shader.FixedLevels.Add( _shader.Textures.IndexOf( binding ) );
		int register = op.Rd;
		for ( int i = 0; i < Components.Length; i++ )
		{
			if ( op.Has( 31 + i ) )
				Write( register++, $"{name}.{Components[i]}" );
		}
	}
}
