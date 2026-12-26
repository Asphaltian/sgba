namespace Emulotl.Switch;

public sealed partial class ShaderTranslator
{
	private const string Lane = "(WaveGetLaneIndex() & 31u)";
	private const string LanesBefore = $"((1u << {Lane}) - 1u)";
	private const string LanesUpTo = $"((2u << {Lane}) - 1u)";

	private bool EmitLane()
	{
		switch ( _instruction.Operation )
		{
			case ShaderOperation.Shfl:
				EmitShuffle();
				return true;
			case ShaderOperation.Fswzadd:
				EmitLaneAdd();
				return true;
			case ShaderOperation.Vote:
				EmitVote();
				return true;
			default:
				return false;
		}
	}

	private void EmitShuffle()
	{
		const int Indexed = 0;
		const int Up = 1;
		const int Down = 2;

		ShaderInstruction op = _instruction;
		string value = Register( op.Ra );
		string index = op.Has( 28 ) ? Number( (uint)op.Field( 20, 5 ) ) : Register( op.Rb );
		string mask = op.Has( 29 ) ? Number( (uint)op.Field( 34, 13 ) ) : Register( op.Rc );
		int mode = op.Field( 30, 2 );

		string segment = Temporary( "uint", $"{mask} >> 8 & 31u" );
		string first = Temporary( "uint", $"{Lane} & {segment}" );
		string source = Temporary( "uint", mode switch
		{
			Indexed => $"{index} & ~{segment} | {first}",
			Up => $"{Lane} - {index}",
			Down => $"{Lane} + {index}",
			_ => $"{Lane} ^ {index}",
		} );
		string isValid = Temporary( "bool", mode == Up ? $"int({source}) >= int({first})" : $"{source} <= ({mask} & 31u & ~{segment} | {first})" );
		string moved = Temporary( "uint", $"WaveReadLaneAt( {value}, WaveGetLaneIndex() & ~31u | {source} & 31u )" );
		Write( op.Rd, Select( isValid, moved, value ) );
		WritePredicate( op.Field( 48, 3 ), isValid );
	}

	private void EmitLaneAdd()
	{
		string sign = Temporary( "uint", $"{Number( (uint)_instruction.Field( 28, 8 ) )} >> (WaveGetLaneIndex() & 3u) * 2u & 3u" );
		string first = Multiply( FloatA(), $"float4(1.0, -1.0, 1.0, 0.0)[{sign}]" );
		string second = Multiply( AsFloat( Register( _instruction.Rb ) ), $"float4(1.0, 1.0, -1.0, 1.0)[{sign}]" );
		WriteFloat( Add( first, second ), _instruction.Has( FlagBit ) );
	}

	private void EmitVote()
	{
		const int All = 0;
		const int Any = 1;

		string votes = Temporary( "uint", Ballot( SourcePredicate() ) );
		string isEveryLane = $"{votes} == {Ballot( "true" )}";
		string result = _instruction.Field( 48, 2 ) switch
		{
			All => isEveryLane,
			Any => $"{votes} != 0u",
			_ => $"{isEveryLane} || {votes} == 0u",
		};

		WritePredicate( _instruction.Field( 45, 3 ), Temporary( "bool", result ) );
		Write( _instruction.Rd, votes );
	}

	private static string Ballot( string condition ) => $"WaveActiveBallot( {condition} )[WaveGetLaneIndex() >> 5]";
}
