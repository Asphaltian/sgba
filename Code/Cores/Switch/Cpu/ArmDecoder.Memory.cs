namespace Emulotl.Switch;

public sealed partial class ArmDecoder
{
	private void DecodeMemory()
	{
		_inst.N = (byte)Bits( 5, 5 );
		uint kind = Bits( 27, 3 );
		if ( kind == 1 && !Bit( 26 ) && !Bit( 24 ) )
			DecodeExclusive();
		else if ( kind == 1 && Bit( 26 ) )
			DecodeStructures();
		else if ( kind == 3 && !Bit( 24 ) )
			DecodeLiteral();
		else if ( kind == 5 )
			DecodePair();
		else if ( kind == 7 )
			DecodeSingle();
	}

	private void DecodeExclusive()
	{
		uint size = Bits( 30, 2 );
		Type access = Accesses[size];
		bool pair = Bit( 21 );
		if ( Bit( 23 ) )
		{
			if ( pair ) return;
			Type at = Of( typeof( AtOffset<,> ), N, K );
			if ( Bit( 22 ) ) Emit( typeof( LoadAcquire<,,> ), access, D, at );
			else Emit( typeof( StoreRelease<,,> ), access, D, at );
			return;
		}

		if ( pair && size < 2 ) return;
		if ( Bit( 22 ) )
		{
			if ( pair ) Emit( typeof( LoadExclusivePair<,,,> ), access, D, A, N );
			else Emit( typeof( LoadExclusive<,,> ), access, D, N );
		}
		else
		{
			if ( pair ) Emit( typeof( StoreExclusivePair<,,,,> ), access, D, A, N, M );
			else Emit( typeof( StoreExclusive<,,,> ), access, D, N, M );
		}
	}

	private void DecodeLiteral()
	{
		_relative = true;
		_inst.Imm = _pc + (ulong)(Signed( 5, 19 ) << 2);
		uint size = Bits( 30, 2 );
		Type at = Of( typeof( AtFixed<> ), K );
		if ( Bit( 26 ) )
		{
			_inst.D = (byte)Bits( 0, 5 );
			if ( size == 0 ) Emit( typeof( LoadVector<,,> ), typeof( Access32 ), D, at );
			else if ( size == 1 ) Emit( typeof( LoadVector<,,> ), typeof( Access64 ), D, at );
			else if ( size == 2 ) Emit( typeof( LoadQuad<,,> ), typeof( Access64 ), D, at );
			return;
		}

		if ( size == 0 ) Emit( typeof( Load<,,,,> ), typeof( Access32 ), typeof( Uxtx ), typeof( X ), D, at );
		else if ( size == 1 ) Emit( typeof( Load<,,,,> ), typeof( Access64 ), typeof( Uxtx ), typeof( X ), D, at );
		else if ( size == 2 ) Emit( typeof( Load<,,,,> ), typeof( Access32 ), typeof( Sxtw ), typeof( X ), D, at );
		else EmitNothing();
	}

	private Type Indexed( uint mode ) => mode switch
	{
		1 => Of( typeof( AfterIndex<,> ), N, Of( typeof( ImmValue<> ), K ) ),
		3 => Of( typeof( BeforeIndex<,> ), N, K ),
		_ => Of( typeof( AtOffset<,> ), N, K ),
	};

	private void DecodePair()
	{
		uint size = Bits( 30, 2 );
		bool load = Bit( 22 );
		if ( size == 3 ) return;
		Type at = Indexed( Bits( 23, 2 ) );
		if ( Bit( 26 ) )
		{
			_inst.D = (byte)Bits( 0, 5 );
			_inst.A = (byte)Bits( 10, 5 );
			_inst.Imm = (ulong)(Signed( 15, 7 ) << (int)(size + 2));
			if ( size == 2 ) Emit( load ? typeof( LoadQuadPair<,,,> ) : typeof( StoreQuadPair<,,,> ), typeof( Access64 ), D, A, at );
			else Emit( load ? typeof( LoadVectorPair<,,,> ) : typeof( StoreVectorPair<,,,> ), Accesses[size + 2], D, A, at );
			return;
		}

		bool wide = size == 2;
		if ( size == 1 && (!load || Bits( 23, 2 ) == 0) ) return;
		_inst.Imm = (ulong)(Signed( 15, 7 ) << (wide ? 3 : 2));
		Type access = wide ? typeof( Access64 ) : typeof( Access32 );
		if ( load ) Emit( typeof( LoadPair<,,,,> ), access, size == 1 ? typeof( Sxtw ) : typeof( Uxtx ), D, A, at );
		else Emit( typeof( StorePair<,,,> ), access, D, A, at );
	}

	private void DecodeSingle()
	{
		uint size = Bits( 30, 2 );
		uint operation = Bits( 22, 2 );
		bool vector = Bit( 26 );
		int scale = vector && Bit( 23 ) ? 4 : (int)size;
		if ( vector && Bit( 23 ) && size != 0 ) return;

		Type at;
		if ( Bit( 24 ) )
		{
			_inst.Imm = (ulong)Bits( 10, 12 ) << scale;
			at = Of( typeof( AtOffset<,> ), N, K );
		}
		else if ( !Bit( 21 ) )
		{
			_inst.Imm = (ulong)Signed( 12, 9 );
			at = Indexed( Bits( 10, 2 ) );
		}
		else
		{
			if ( Bits( 10, 2 ) != 2 || !Bit( 14 ) ) return;
			_inst.Imm = Bit( 12 ) ? (ulong)scale : 0;
			at = Of( typeof( AtRegister<,> ), N, Of( typeof( ExtendedValue<,,> ), Extends[Bits( 13, 3 )], M, K ) );
		}

		if ( vector )
		{
			_inst.D = (byte)Bits( 0, 5 );
			bool load = Bit( 22 );
			if ( Bit( 23 ) ) Emit( load ? typeof( LoadQuad<,,> ) : typeof( StoreQuad<,,> ), typeof( Access64 ), D, at );
			else Emit( load ? typeof( LoadVector<,,> ) : typeof( StoreVector<,,> ), Accesses[size], D, at );
			return;
		}

		Type access = Accesses[size];
		if ( operation == 0 )
		{
			Emit( typeof( Store<,,> ), access, D, at );
		}
		else if ( operation == 1 )
		{
			Emit( typeof( Load<,,,,> ), access, typeof( Uxtx ), typeof( X ), D, at );
		}
		else if ( size == 3 )
		{
			if ( operation == 2 ) EmitNothing();
		}
		else if ( size != 2 || operation == 2 )
		{
			Emit( typeof( Load<,,,,> ), access, size == 0 ? typeof( Sxtb ) : size == 1 ? typeof( Sxth ) : typeof( Sxtw ), Size( operation == 2 ), D, at );
		}
	}

	private Type StructureAddress( ulong bytes )
	{
		_inst.Imm = 0;
		if ( !Bit( 23 ) )
			return Of( typeof( AtOffset<,> ), N, K );

		_inst.M = (byte)Bits( 16, 5 );
		_inst.Imm = bytes;
		return Of( typeof( AfterIndex<,> ), N, _inst.M == 31 ? Of( typeof( ImmValue<> ), K ) : Value( M ) );
	}

	private void DecodeStructures()
	{
		if ( Bit( 31 ) || !Bit( 23 ) && Bits( 16, 5 ) != 0 ) return;
		_inst.D = (byte)Bits( 0, 5 );
		bool load = Bit( 22 );
		bool wide = Bit( 30 );
		if ( !Bit( 24 ) )
		{
			if ( Bit( 21 ) ) return;
			(int repeats, int structure) = Bits( 12, 4 ) switch
			{
				0 => (1, 4),
				2 => (4, 1),
				4 => (1, 3),
				6 => (3, 1),
				7 => (1, 1),
				8 => (1, 2),
				10 => (2, 1),
				_ => (0, 0),
			};
			uint lane = Bits( 10, 2 );
			if ( repeats == 0 || lane == 3 && !wide && structure > 1 ) return;
			Type at = StructureAddress( (ulong)(repeats * structure * (wide ? 16 : 8)) );
			if ( structure == 1 && repeats < 3 )
			{
				DecodeWholeRegisters( load, wide, repeats == 2, at );
				return;
			}

			Emit( typeof( LoadStructures<,,,,,,> ), LaneTypes[lane], ShapeOf( wide ), Flag( load ), Constant( (ulong)repeats ), Constant( (ulong)structure ), D, at );
			return;
		}

		uint opcode = Bits( 13, 3 );
		int count = (int)((opcode & 1) << 1 | Bits( 21, 1 )) + 1;
		uint size = Bits( 10, 2 );
		uint index = Bits( 30, 1 ) << 3 | Bits( 12, 1 ) << 2 | size;
		uint kind = opcode >> 1;
		if ( kind == 3 )
		{
			if ( !load || Bit( 12 ) ) return;
			Type repeat = StructureAddress( (ulong)count << (int)size );
			Emit( typeof( LoadRepeat<,,,,> ), LaneTypes[size], ShapeOf( wide ), Constant( (ulong)count ), D, repeat );
			return;
		}

		uint scale = kind;
		if ( kind == 1 )
		{
			if ( (size & 1) != 0 ) return;
			index >>= 1;
		}
		else if ( kind == 2 )
		{
			if ( size == 1 && !Bit( 12 ) )
			{
				scale = 3;
				index >>= 3;
			}
			else if ( size == 0 )
			{
				index >>= 2;
			}
			else
			{
				return;
			}
		}

		Type address = StructureAddress( (ulong)count << (int)scale );
		_inst.Imm2 = index;
		if ( count == 1 )
			Emit( typeof( LoadOneLane<,,,,> ), LaneTypes[scale], Flag( load ), D, J, address );
		else
			Emit( typeof( LoadLane<,,,,,> ), LaneTypes[scale], Flag( load ), Constant( (ulong)count ), D, J, address );
	}

	private void DecodeWholeRegisters( bool load, bool wide, bool isPair, Type at )
	{
		if ( !isPair )
		{
			if ( wide )
				Emit( load ? typeof( LoadQuad<,,> ) : typeof( StoreQuad<,,> ), typeof( Access64 ), D, at );
			else
				Emit( load ? typeof( LoadVector<,,> ) : typeof( StoreVector<,,> ), typeof( Access64 ), D, at );
			return;
		}

		_inst.A = (byte)(_inst.D + 1 & 31);
		if ( wide )
			Emit( load ? typeof( LoadQuadPair<,,,> ) : typeof( StoreQuadPair<,,,> ), typeof( Access64 ), D, A, at );
		else
			Emit( load ? typeof( LoadVectorPair<,,,> ) : typeof( StoreVectorPair<,,,> ), typeof( Access64 ), D, A, at );
	}
}
