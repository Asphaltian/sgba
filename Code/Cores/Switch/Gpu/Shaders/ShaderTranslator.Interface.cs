namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const int Layer = 0x64;
	private const int PointSize = 0x6C;
	private const int PositionStart = 0x70;
	private const int UserStart = 0x80;
	private const int UserEnd = UserStart + TranslatedShader.UserAttributes * 0x10;
	private const int ClipDistanceStart = 0x2C0;
	private const int ClipDistanceEnd = 0x2E0;
	private const int PointCoordinate = 0x2E0;
	private const int InstanceIdentifier = 0x2F8;
	private const int VertexIdentifier = 0x2FC;
	private const int FrontFacing = 0x3FC;
	private const string Components = "xyzw";

	private bool EmitInterface()
	{
		ShaderInstruction op = _instruction;
		switch ( op.Operation )
		{
			case ShaderOperation.Ald:
				EmitAttributeLoad();
				return true;
			case ShaderOperation.Ast:
				EmitAttributeStore();
				return true;
			case ShaderOperation.Ipa:
				EmitInterpolation();
				return true;
			case ShaderOperation.Al2p:
				Write( op.Rd, $"{Register( op.Ra )} + {Number( (uint)(op.Field( 20, 11 ) << 21 >> 21) )}" );
				return true;
			case ShaderOperation.Ldc:
				EmitUniformLoad();
				return true;
			case ShaderOperation.S2r:
				EmitSpecialRegister();
				return true;
			default:
				return false;
		}
	}

	private static char GetComponent( int offset ) => Components[offset >> 2 & 3];

	private static bool IsIndexed( in ShaderInstruction op ) => op.Field( 20, 11 ) == 0 && op.Ra != ShaderInstruction.ZeroRegister;

	private void EmitAttributeLoad()
	{
		ShaderInstruction op = _instruction;
		if ( IsIndexed( op ) || op.Has( 31 ) )
		{
			Miss( "Indexed attribute load" );
			return;
		}

		bool isOutput = op.Has( 32 );
		for ( int i = 0; i <= op.Field( 47, 2 ); i++ )
		{
			int offset = op.Field( 20, 11 ) + i * 4;
			Write( op.Rd + i, isOutput ? LoadOutput( offset ) : _shader.Stage == ShaderStage.Geometry ? LoadEntry( offset, Register( op.Rc ) ) : LoadInput( offset ) );
		}
	}

	private string LoadInput( int offset )
	{
		switch ( offset )
		{
			case >= UserStart and < UserEnd:
				int attribute = offset - UserStart >> 4;
				_shader.Inputs[attribute] |= (byte)(1 << (offset >> 2 & 3));
				return $"a{attribute}.{GetComponent( offset )}";
			case InstanceIdentifier:
				_shader.ReadsInstance = true;
				return "instance";
			case VertexIdentifier:
				return "vertex";
			default:
				Miss( $"Attribute load 0x{offset:X}" );
				return "0u";
		}
	}

	private string LoadOutput( int offset )
	{
		if ( offset is >= UserStart and < UserEnd )
			return $"{Output( offset )}";
		if ( offset is >= PositionStart and < UserStart )
			return $"asuint(position.{GetComponent( offset )})";

		Miss( $"Output load 0x{offset:X}" );
		return "0u";
	}

	private string Output( int offset )
	{
		int attribute = offset - UserStart >> 4;
		_shader.Outputs[attribute] |= (byte)(1 << (offset >> 2 & 3));
		return $"o{attribute}.{GetComponent( offset )}";
	}

	private void EmitAttributeStore()
	{
		ShaderInstruction op = _instruction;
		if ( IsIndexed( op ) || op.Has( 31 ) )
		{
			Miss( "Indexed attribute store" );
			return;
		}

		for ( int i = 0; i <= op.Field( 47, 2 ); i++ )
		{
			int offset = op.Field( 20, 11 ) + i * 4;
			string value = Register( op.Rd == ShaderInstruction.ZeroRegister ? op.Rd : op.Rd + i );
			switch ( offset )
			{
				case >= UserStart and < UserEnd:
					Line( $"{Output( offset )} = {value};" );
					break;
				case Layer:
					_shader.WritesLayer = true;
					Line( $"layer = {value};" );
					break;
				case PointSize:
					_shader.WritesPointSize = true;
					Line( $"pointSize = {AsFloat( value )};" );
					break;
				case >= PositionStart and < UserStart:
					_shader.WritesPosition = true;
					Line( $"position.{GetComponent( offset )} = {AsFloat( value )};" );
					break;
				case >= ClipDistanceStart and < ClipDistanceEnd:
					int index = offset - ClipDistanceStart >> 2;
					_shader.ClipDistances |= (byte)(1 << index);
					Line( $"clip[{index}] = {AsFloat( value )};" );
					break;
				default:
					Miss( $"Attribute store 0x{offset:X}" );
					break;
			}
		}
	}

	private void EmitInterpolation()
	{
		const int Scaled = 1;

		ShaderInstruction op = _instruction;
		if ( op.Has( 38 ) )
		{
			Miss( "Indexed interpolation" );
			return;
		}

		int offset = op.Field( 28, 10 );
		string value;
		switch ( offset )
		{
			case >= UserStart and < UserEnd:
				int attribute = offset - UserStart >> 4;
				Interpolation kind = _header.GetInterpolation( attribute );
				_shader.Inputs[attribute] |= (byte)(1 << (offset >> 2 & 3));
				_shader.Interpolations[attribute] = kind;
				value = $"i{attribute}.{GetComponent( offset )}";
				if ( kind == Interpolation.Constant )
				{
					if ( op.Field( 54, 2 ) != Scaled && !op.Has( 51 ) )
					{
						Write( op.Rd, value );
						return;
					}

					value = AsFloat( value );
				}
				else if ( kind == Interpolation.Perspective )
				{
					_shader.ReadsPosition = true;
					value = Multiply( value, "fragment.w" );
				}

				break;
			case >= PositionStart and < UserStart:
				_shader.ReadsPosition = true;
				value = $"fragment.{GetComponent( offset )}";
				break;
			case PointCoordinate or PointCoordinate + 4:
				_shader.ReadsPointCoordinate = true;
				value = $"pointCoordinate.{GetComponent( offset )}";
				break;
			case Layer:
				_shader.ReadsLayer = true;
				Write( op.Rd, "layer" );
				return;
			case FrontFacing:
				_shader.ReadsFacing = true;
				Write( op.Rd, AsMask( "isFront" ) );
				return;
			default:
				Miss( $"Interpolation 0x{offset:X}" );
				return;
		}

		if ( op.Field( 54, 2 ) == Scaled )
			value = Multiply( value, AsFloat( Register( op.Rb ) ) );
		WriteFloat( Clamp( value, op.Has( 51 ) ) );
	}

	private void EmitUniformLoad()
	{
		const int WordSize = 4;
		const int PairSize = 5;

		ShaderInstruction op = _instruction;
		int size = op.Field( 48, 3 );
		int slot = op.Field( 36, 5 );
		int offset = (short)op.Field( 20, 16 );
		bool isDynamic = op.Ra != ShaderInstruction.ZeroRegister;
		if ( isDynamic && op.Field( 44, 2 ) >= 2 )
		{
			Miss( "Uniform buffer selected by a register" );
			return;
		}

		string address = isDynamic ? Temporary( "uint", $"{Register( op.Ra )} + {Number( (uint)offset )}" ) : null;
		for ( int i = 0; i < (size == PairSize ? 2 : 1); i++ )
		{
			string value;
			if ( isDynamic )
			{
				_shader.UniformSizes[slot] = TranslatedShader.UniformLimit;
				value = $"ReadUniform( u{slot}, ({address} >> 2) + {i} )";
			}
			else
			{
				value = Uniform( slot, (offset >> 2) + i );
			}

			if ( size < WordSize )
				value = ExtractSmall( value, size, isDynamic ? $"(({address} & 3u) * 8u)" : Number( (uint)(offset & 3) * 8 ) );
			Write( op.Rd + i, value );
		}
	}

	private void EmitSpecialRegister()
	{
		const int LaneIndex = 0;
		const int Invocation = 17;
		const int VerticalDirection = 18;
		const int ThreadKill = 19;
		const int InvocationInformation = 29;
		const int PlanarScale = 30;
		const int DepthScale = 31;
		const int PackedThread = 32;
		const int Thread = 33;
		const int Group = 37;
		const int SameLane = 56;
		const int LowerLanes = 57;
		const int LowerOrSameLanes = 58;
		const int HigherLanes = 59;
		const int HigherOrSameLanes = 60;

		int register = _instruction.Field( 20, 8 );
		bool isCompute = _shader.Stage == ShaderStage.Compute;
		string value = register switch
		{
			LaneIndex => Lane,
			Invocation when _shader.Stage == ShaderStage.Geometry => "0u",
			VerticalDirection => "0x3F800000u",
			ThreadKill when _shader.Stage == ShaderStage.Fragment => AsMask( "IsHelperLane()" ),
			InvocationInformation => _shader.Stage switch
			{
				ShaderStage.Vertex => "0x30000u",
				ShaderStage.Geometry => "(vertexCount << 16)",
				_ => "0u",
			},
			PlanarScale or DepthScale => "0u",
			PackedThread when isCompute => "(thread.x | thread.y << 16 | thread.z << 26)",
			>= Thread and < Thread + 3 when isCompute => $"thread.{Components[register - Thread]}",
			>= Group and < Group + 3 when isCompute => $"group.{Components[register - Group]}",
			SameLane => $"1u << {Lane}",
			LowerLanes => LanesBefore,
			LowerOrSameLanes => LanesUpTo,
			HigherLanes => $"~{LanesUpTo}",
			HigherOrSameLanes => $"~{LanesBefore}",
			_ => null,
		};

		if ( value is null )
			Miss( $"Special register {register}" );
		Write( _instruction.Rd, value ?? "0u" );
	}

	private void EmitExit()
	{
		const int Targets = 8;
		const int ComponentCount = 4;

		if ( _shader.Stage != ShaderStage.Fragment )
			return;

		int register = 0;
		for ( int target = 0; target < Targets; target++ )
		{
			uint mask = _header.TargetMask >> target * ComponentCount & 0xF;
			if ( mask == 0 )
				continue;

			string values = string.Join( ", ", Enumerable.Range( 0, ComponentCount ).Select( i => (mask >> i & 1) != 0 ? Register( register + i ) : "0u" ) );
			Line( $"COLOR( {target}u, {values} )" );
			register += ComponentCount;
		}

		if ( _header.WritesDepth )
			Line( $"DEPTH( {AsFloat( Register( System.Numerics.BitOperations.PopCount( _header.TargetMask ) + 1 ) )} )" );
	}
}
