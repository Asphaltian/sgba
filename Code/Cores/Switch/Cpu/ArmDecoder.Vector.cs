namespace Emulotl.Switch;

public sealed partial class ArmDecoder
{
	private static readonly Type[] LaneTypes = [typeof( LaneB ), typeof( LaneH ), typeof( LaneS ), typeof( LaneD )];
	private static readonly Type On = typeof( Yes );
	private static readonly Type Off = typeof( No );

	private static Type ShapeOf( bool wide ) => wide ? typeof( Shape128 ) : typeof( Shape64 );
	private static Type Signs( bool unsigned ) => unsigned ? Off : On;
	private static Type Lanes => Of( typeof( LaneOf<> ), M );
	private static Type Constants => Of( typeof( Immediate<> ), K );
	private static Type Bitwise( Type operation ) => Of( typeof( Bitwise<> ), operation );
	private static Type Mode( Rounding mode ) => Constant( (ulong)mode );
	private static Type Test( FloatTest test, bool magnitude = false ) => Of( typeof( FloatCompare<,> ), Constant( (ulong)test ), Flag( magnitude ) );
	private static Type Max( bool minimum, bool number ) => Of( typeof( FloatMax<,> ), Flag( !minimum ), Flag( number ) );

	private void EmitEach( Type element, Type lane, Type shape, Type source )
	{
		bool whole = shape != typeof( Scalar ) && element.IsAssignableTo( typeof( IFloatElement ) );
		Emit( whole ? typeof( EachFloat<,,,,,> ) : typeof( Each<,,,,,> ), element, lane, shape, D, N, source );
	}

	private void DecodeVector()
	{
		if ( Bit( 28 ) )
		{
			if ( Bit( 30 ) ) DecodeScalarVector();
			else DecodeFloat();
			return;
		}

		if ( Bit( 31 ) ) return;
		bool wide = Bit( 30 );
		uint size = Bits( 22, 2 );
		if ( Bit( 24 ) )
		{
			if ( !Bit( 10 ) )
				DecodeByElement( wide, false );
			else if ( Bit( 23 ) )
				return;
			else if ( Bits( 19, 4 ) == 0 )
				DecodeModifiedImmediate( wide );
			else
				DecodeShiftImmediate( wide, false );
			return;
		}

		if ( Bit( 21 ) )
		{
			if ( Bit( 10 ) ) DecodeThreeSame( wide, false );
			else if ( !Bit( 11 ) ) DecodeThreeDifferent( wide, false );
			else if ( Bits( 17, 4 ) == 0 ) DecodeTwoRegister( wide, false );
			else if ( Bits( 17, 4 ) == 8 ) DecodeAcross( wide );
			else if ( Bits( 17, 4 ) == 4 && size == 0 && wide && !Bit( 29 ) ) DecodeAes();
			return;
		}

		if ( Bit( 10 ) && !Bit( 15 ) && Bits( 21, 3 ) == 0 )
		{
			DecodeCopy( wide );
		}
		else if ( Bit( 29 ) )
		{
			if ( size != 0 || Bit( 10 ) || Bit( 15 ) || !wide && Bit( 14 ) ) return;
			_inst.Imm = Bits( 11, 4 );
			Emit( typeof( ExtractVector<,,,,> ), ShapeOf( wide ), D, N, M, K );
		}
		else if ( !Bit( 11 ) && !Bit( 10 ) && !Bit( 15 ) && size == 0 )
		{
			Emit( typeof( TableLookup<,,,,,> ), Flag( Bit( 12 ) ), ShapeOf( wide ), Constant( (ulong)(Bits( 13, 2 ) + 1) ), D, N, M );
		}
		else if ( Bits( 10, 2 ) == 2 && !Bit( 15 ) )
		{
			uint operation = Bits( 12, 3 );
			if ( (operation & 3) == 0 || size == 3 && !wide ) return;
			PermuteKind kind = operation switch
			{
				1 => PermuteKind.Uzp1,
				2 => PermuteKind.Trn1,
				3 => PermuteKind.Zip1,
				5 => PermuteKind.Uzp2,
				6 => PermuteKind.Trn2,
				_ => PermuteKind.Zip2,
			};
			Emit( typeof( Permute<,,,,,> ), Constant( (ulong)kind ), LaneTypes[size], ShapeOf( wide ), D, N, M );
		}
	}

	private void DecodeCopy( bool wide )
	{
		uint pattern = Bits( 16, 5 );
		if ( (pattern & 15) == 0 ) return;
		int scale = System.Numerics.BitOperations.TrailingZeroCount( pattern );
		Type lane = LaneTypes[scale];
		_inst.Imm = pattern >> (scale + 1);
		uint operation = Bits( 11, 4 );
		if ( Bit( 29 ) )
		{
			if ( !wide ) return;
			_inst.Imm2 = operation >> scale;
			Emit( typeof( InsertElement<,,,,> ), lane, D, N, K, J );
			return;
		}

		if ( operation == 0 )
		{
			if ( scale == 3 && !wide ) return;
			Emit( typeof( Duplicate<,,,> ), lane, ShapeOf( wide ), D, Of( typeof( ElementOf<,> ), N, K ) );
		}
		else if ( operation == 1 )
		{
			if ( scale == 3 && !wide ) return;
			_inst.N = Zero( _inst.N );
			Emit( typeof( DuplicateRegister<,,,> ), lane, ShapeOf( wide ), D, N );
		}
		else if ( operation == 3 )
		{
			if ( !wide ) return;
			_inst.N = Zero( _inst.N );
			Emit( typeof( InsertRegister<,,,> ), lane, D, N, K );
		}
		else if ( operation is 5 or 7 )
		{
			bool signed = operation == 5;
			if ( signed ? scale == 3 || scale == 2 && !wide : (scale == 3) != wide ) return;
			_inst.D = Zero( _inst.D );
			Emit( typeof( MoveToRegister<,,,,,> ), Flag( signed ), Size( wide ), lane, D, N, K );
		}
	}

	private void DecodeModifiedImmediate( bool wide )
	{
		if ( Bit( 11 ) ) return;
		uint mode = Bits( 12, 4 );
		bool inverted = Bit( 29 );
		ulong value = Bits( 16, 3 ) << 5 | Bits( 5, 5 );
		ulong expanded;
		if ( mode < 8 )
			expanded = value << (int)(mode >> 1) * 8 << 32 | value << (int)(mode >> 1) * 8;
		else if ( mode < 12 )
			expanded = (value << (int)(mode >> 1 & 1) * 8) * 0x0001000100010001;
		else if ( mode == 12 )
			expanded = (value << 8 | 0xFF) * 0x0000000100000001;
		else if ( mode == 13 )
			expanded = (value << 16 | 0xFFFF) * 0x0000000100000001;
		else if ( mode == 14 && !inverted )
			expanded = value * 0x0101010101010101;
		else if ( mode == 14 )
		{
			expanded = 0;
			for ( int bit = 0; bit < 8; bit++ )
			{
				if ( (value >> bit & 1) != 0 ) expanded |= 0xFFUL << (bit * 8);
			}
		}
		else if ( !inverted )
			expanded = ExpandFloat( (uint)value, false ) * 0x0000000100000001;
		else if ( wide )
			expanded = ExpandFloat( (uint)value, true );
		else
			return;

		if ( mode < 12 && (mode & 1) != 0 )
		{
			_inst.Imm = expanded;
			EmitEach( Bitwise( inverted ? typeof( BicKeepBits ) : typeof( OrrKeepBits ) ), typeof( LaneD ), ShapeOf( wide ), Constants );
			return;
		}

		_inst.Imm = inverted && mode < 14 ? ~expanded : expanded;
		Emit( typeof( SetVector<,,> ), ShapeOf( wide ), D, K );
	}

	private static ulong ExpandFloat( uint value, bool is64 )
	{
		ulong sign = value >> 7;
		ulong top = value >> 6 & 1;
		ulong rest = value & 0x3F;
		return is64
			? sign << 63 | (top ^ 1) << 62 | (top != 0 ? 0xFFUL << 54 : 0) | rest << 48
			: sign << 31 | (top ^ 1) << 30 | (top != 0 ? 0x1FUL << 25 : 0) | rest << 19;
	}

	private void DecodeShiftImmediate( bool wide, bool scalar )
	{
		uint pattern = Bits( 16, 7 );
		uint high = pattern >> 3;
		if ( high == 0 ) return;
		int scale = System.Numerics.BitOperations.Log2( high );
		int bits = 8 << scale;
		int right = bits * 2 - (int)pattern;
		int left = (int)pattern - bits;
		bool unsigned = Bit( 29 );
		uint operation = Bits( 11, 5 );
		Type lane = LaneTypes[scale];
		Type shape = scalar ? typeof( Scalar ) : ShapeOf( wide );
		bool narrow = operation is >= 16 and <= 20;
		if ( scale == 3 && !wide && !scalar ) return;
		if ( narrow && scale == 3 ) return;
		if ( scalar && operation <= 10 && scale != 3 ) return;

		_inst.Imm = (ulong)right;
		switch ( operation )
		{
			case 0:
			case 2:
			case 4:
			case 6:
				EmitEach( Of( typeof( ShiftRightLane<,,> ), Signs( unsigned ), Flag( operation >= 4 ), Flag( (operation & 2) != 0 ) ), lane, shape, Constants );
				break;
			case 8 when unsigned:
				EmitEach( typeof( ShiftRightInsert ), lane, shape, Constants );
				break;
			case 10:
				_inst.Imm = (ulong)left;
				EmitEach( unsigned ? typeof( ShiftLeftInsert ) : typeof( ShiftLeftLane ), lane, shape, Constants );
				break;
			case 12 when unsigned:
				_inst.Imm = (ulong)left;
				EmitEach( typeof( ShiftLeftUnsigned ), lane, shape, Constants );
				break;
			case 14:
				_inst.Imm = (ulong)left;
				EmitEach( Of( typeof( ShiftLane<,,> ), Signs( unsigned ), Off, On ), lane, shape, Constants );
				break;
			case 16:
			case 17:
				if ( scalar && !unsigned ) return;
				EmitNarrow( unsigned ? On : Off, Off, Flag( operation == 17 ), Flag( unsigned ), lane, wide && !scalar, shape );
				break;
			case 18:
			case 19:
				EmitNarrow( Signs( unsigned ), Signs( unsigned ), Flag( operation == 19 ), On, lane, wide && !scalar, shape );
				break;
			case 20 when !scalar:
				_inst.Imm = (ulong)left;
				Emit( typeof( LengthenShift<,,,,,> ), Signs( unsigned ), lane, Flag( wide ), D, N, K );
				break;
			case 28 when scale >= 2:
				EmitEach( Of( typeof( IntegerToFloat<> ), Signs( unsigned ) ), lane, shape, Constants );
				break;
			case 31 when scale >= 2:
				EmitEach( Of( typeof( FloatToInteger<,> ), Mode( Rounding.Zero ), Signs( unsigned ) ), lane, shape, Constants );
				break;
		}
	}

	private void EmitNarrow( Type source, Type target, Type rounding, Type saturate, Type lane, bool upper, Type shape )
		=> Emit( typeof( NarrowShift<,,,,,,,,,> ), source, target, rounding, saturate, lane, Flag( upper ), shape, D, N, K );

	private void DecodeThreeSame( bool wide, bool scalar )
	{
		uint operation = Bits( 11, 5 );
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		Type shape = scalar ? typeof( Scalar ) : ShapeOf( wide );
		if ( operation >= 24 )
		{
			DecodeFloatThreeSame( operation, unsigned, wide, scalar, shape );
			return;
		}

		Type lane = LaneTypes[size];
		Type sign = Signs( unsigned );
		if ( operation == 3 )
		{
			if ( scalar ) return;
			Type bits = ((unsigned ? 4 : 0) + (int)size) switch
			{
				0 => typeof( AndBits ),
				1 => typeof( BicBits ),
				2 => typeof( OrrBits ),
				3 => typeof( OrnBits ),
				4 => typeof( EorBits ),
				5 => typeof( SelectBits ),
				6 => typeof( InsertTrueBits ),
				_ => typeof( InsertFalseBits ),
			};
			if ( bits == typeof( OrrBits ) && wide && _inst.N == _inst.M )
				Emit( typeof( CopyVector<,> ), D, N );
			else
				EmitEach( Bitwise( bits ), typeof( LaneD ), shape, Lanes );
			return;
		}

		bool allows64 = operation is 1 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 16 or 17 or 23;
		if ( size == 3 && (!allows64 || !wide && !scalar) ) return;
		if ( scalar && operation is not (1 or 5 or 9 or 11 or 22) && size != 3 ) return;
		if ( operation == 23 )
		{
			if ( unsigned || scalar ) return;
			Emit( typeof( Pairwise<,,,,,> ), typeof( AddLane ), lane, shape, D, N, M );
			return;
		}

		if ( operation is 20 or 21 )
		{
			if ( scalar ) return;
			Emit( typeof( Pairwise<,,,,,> ), Of( operation == 20 ? typeof( MaxLane<> ) : typeof( MinLane<> ), sign ), lane, shape, D, N, M );
			return;
		}

		if ( operation == 22 && (size is 0 or 3) ) return;
		if ( operation == 19 && unsigned && size != 0 ) return;
		if ( scalar && (operation is 0 or 2 or 4 or 12 or 13 or 14 or 15 or 18 or 19) ) return;
		Type element = operation switch
		{
			0 => Of( typeof( HalvingAddLane<,> ), sign, Off ),
			1 => Of( typeof( SaturatingAddLane<> ), sign ),
			2 => Of( typeof( HalvingAddLane<,> ), sign, On ),
			4 => Of( typeof( HalvingSubLane<> ), sign ),
			5 => Of( typeof( SaturatingSubLane<> ), sign ),
			6 => Of( typeof( GreaterLane<> ), sign ),
			7 => Of( typeof( AtLeastLane<> ), sign ),
			8 => Of( typeof( ShiftLane<,,> ), sign, Off, Off ),
			9 => Of( typeof( ShiftLane<,,> ), sign, Off, On ),
			10 => Of( typeof( ShiftLane<,,> ), sign, On, Off ),
			11 => Of( typeof( ShiftLane<,,> ), sign, On, On ),
			12 => Of( typeof( MaxLane<> ), sign ),
			13 => Of( typeof( MinLane<> ), sign ),
			14 => Of( typeof( DifferenceLane<,> ), sign, Off ),
			15 => Of( typeof( DifferenceLane<,> ), sign, On ),
			16 => unsigned ? typeof( SubLane ) : typeof( AddLane ),
			17 => unsigned ? typeof( EqualLane ) : typeof( TestLane ),
			18 => unsigned ? typeof( MulSubLane ) : typeof( MulAddLane ),
			19 => unsigned ? typeof( PolynomialMul ) : typeof( MulLane ),
			_ => Of( typeof( DoublingHigh<> ), Flag( unsigned ) ),
		};
		EmitEach( element, lane, shape, Lanes );
	}

	private void DecodeFloatThreeSame( uint operation, bool unsigned, bool wide, bool scalar, Type shape )
	{
		bool is64 = Bit( 22 );
		bool high = Bit( 23 );
		if ( is64 && !wide && !scalar ) return;
		Type lane = is64 ? typeof( LaneD ) : typeof( LaneS );
		uint key = (unsigned ? 16u : 0) | (high ? 8u : 0) | operation - 24;
		Type pairwise = key switch
		{
			16 => Max( false, true ),
			18 => typeof( FloatAdd ),
			22 => Max( false, false ),
			24 => Max( true, true ),
			30 => Max( true, false ),
			_ => null,
		};
		if ( pairwise != null )
		{
			if ( scalar )
				return;
			if ( pairwise == typeof( FloatAdd ) && !is64 )
				Emit( typeof( PairwiseAdd<,,,> ), shape, D, N, M );
			else
				Emit( typeof( Pairwise<,,,,,> ), pairwise, lane, shape, D, N, M );
			return;
		}

		Type element = key switch
		{
			0 => Max( false, true ),
			1 => Of( typeof( FloatMulAdd<> ), Off ),
			2 => typeof( FloatAdd ),
			3 => typeof( FloatMulExtended ),
			4 => Test( FloatTest.Equal ),
			6 => Max( false, false ),
			7 => typeof( FloatReciprocalStep ),
			8 => Max( true, true ),
			9 => Of( typeof( FloatMulAdd<> ), On ),
			10 => typeof( FloatSub ),
			14 => Max( true, false ),
			15 => typeof( FloatRootStep ),
			19 => typeof( FloatMul ),
			20 => Test( FloatTest.AtLeast ),
			21 => Test( FloatTest.AtLeast, true ),
			23 => typeof( FloatDiv ),
			26 => typeof( FloatDifference ),
			28 => Test( FloatTest.Greater ),
			29 => Test( FloatTest.Greater, true ),
			_ => null,
		};
		if ( element == null || scalar && key is not (3 or 4 or 7 or 15 or 20 or 21 or 26 or 28 or 29) ) return;
		EmitEach( element, lane, shape, Lanes );
	}

	private void DecodeThreeDifferent( bool wide, bool scalar )
	{
		uint operation = Bits( 12, 4 );
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		Type sign = Signs( unsigned );
		Type upper = Flag( wide && !scalar );
		Type shape = scalar ? typeof( Scalar ) : typeof( Shape64 );
		if ( operation == 14 && !unsigned && !scalar )
		{
			if ( size == 3 ) Emit( typeof( PolynomialLong<,,,> ), upper, D, N, M );
			else if ( size == 0 ) Emit( typeof( LengthenLanes<,,,,,,,> ), typeof( PolynomialMul ), Off, typeof( LaneB ), upper, shape, D, N, Lanes );
			return;
		}

		if ( size == 3 ) return;
		Type lane = LaneTypes[size];
		bool doubling = operation is 9 or 11 or 13;
		if ( doubling && (unsigned || size == 0) || scalar && !doubling || operation >= 14 ) return;
		if ( operation is 1 or 3 )
		{
			Emit( typeof( Widen<,,,,,,> ), operation == 1 ? typeof( AddLane ) : typeof( SubLane ), sign, lane, upper, D, N, M );
			return;
		}

		if ( operation is 4 or 6 )
		{
			Emit( typeof( NarrowHigh<,,,,,,> ), operation == 4 ? typeof( AddLane ) : typeof( SubLane ), Flag( unsigned ), lane, upper, D, N, M );
			return;
		}

		Type element = operation switch
		{
			0 => typeof( AddLane ),
			2 => typeof( SubLane ),
			5 => Of( typeof( DifferenceLane<,> ), sign, On ),
			7 => Of( typeof( DifferenceLane<,> ), sign, Off ),
			8 => typeof( MulAddLane ),
			9 => Of( typeof( DoublingLong<,> ), On, Off ),
			10 => typeof( MulSubLane ),
			11 => Of( typeof( DoublingLong<,> ), Off, On ),
			12 => typeof( MulLane ),
			_ => Of( typeof( DoublingLong<,> ), Off, Off ),
		};
		if ( doubling )
			Emit( typeof( LengthenLanes<,,,,,,,> ), element, sign, lane, upper, shape, D, N, Lanes );
		else
			Emit( typeof( Lengthen<,,,,,,> ), element, sign, lane, upper, D, N, Lanes );
	}

	private void DecodeByElement( bool wide, bool scalar )
	{
		uint operation = Bits( 12, 4 );
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		Type shape = scalar ? typeof( Scalar ) : ShapeOf( wide );
		Type source = Of( typeof( ElementOf<,> ), M, K );
		if ( operation is 1 or 5 or 9 )
		{
			if ( size < 2 || unsigned && operation != 9 ) return;
			bool is64 = size == 3;
			if ( is64 && (Bit( 21 ) || !wide && !scalar) ) return;
			_inst.Imm = is64 ? Bits( 11, 1 ) : Bits( 11, 1 ) << 1 | Bits( 21, 1 );
			Type multiply = operation == 9
				? unsigned ? typeof( FloatMulExtended ) : typeof( FloatMul )
				: Of( typeof( FloatMulAdd<> ), Flag( operation == 5 ) );
			EmitEach( multiply, is64 ? typeof( LaneD ) : typeof( LaneS ), shape, source );
			return;
		}

		if ( size is 0 or 3 ) return;
		if ( size == 1 )
		{
			_inst.M &= 15;
			_inst.Imm = Bits( 11, 1 ) << 2 | Bits( 20, 2 );
		}
		else
		{
			_inst.Imm = Bits( 11, 1 ) << 1 | Bits( 21, 1 );
		}

		Type lane = LaneTypes[size];
		if ( scalar && operation is not (3 or 7 or 11 or 12 or 13) ) return;
		switch ( operation )
		{
			case 0 when unsigned:
				EmitEach( typeof( MulAddLane ), lane, shape, source );
				break;
			case 4 when unsigned:
				EmitEach( typeof( MulSubLane ), lane, shape, source );
				break;
			case 8 when !unsigned:
				EmitEach( typeof( MulLane ), lane, shape, source );
				break;
			case 12 or 13 when !unsigned:
				EmitEach( Of( typeof( DoublingHigh<> ), Flag( operation == 13 ) ), lane, shape, source );
				break;
			case 2:
			case 6:
			case 10:
				Emit( typeof( Lengthen<,,,,,,> ), operation == 2 ? typeof( MulAddLane ) : operation == 6 ? typeof( MulSubLane ) : typeof( MulLane ),
					Signs( unsigned ), lane, Flag( wide ), D, N, source );
				break;
			case 3 or 7 or 11 when !unsigned:
				Emit( typeof( LengthenLanes<,,,,,,,> ), Of( typeof( DoublingLong<,> ), Flag( operation == 3 ), Flag( operation == 7 ) ),
					On, lane, Flag( wide && !scalar ), scalar ? typeof( Scalar ) : typeof( Shape64 ), D, N, source );
				break;
		}
	}

	private void DecodeTwoRegister( bool wide, bool scalar )
	{
		uint operation = Bits( 12, 5 );
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		Type shape = scalar ? typeof( Scalar ) : ShapeOf( wide );
		Type lane = LaneTypes[size];
		Type sign = Signs( unsigned );
		_inst.Imm = 0;
		if ( operation >= 22 || (operation is >= 12 and < 18) && size >= 2 )
		{
			DecodeFloatTwoRegister( operation, unsigned, wide, scalar, shape );
			return;
		}

		if ( operation is 18 or 20 )
		{
			if ( size == 3 ) return;
			Type upper = Flag( wide && !scalar );
			if ( operation == 18 )
			{
				if ( scalar && !unsigned ) return;
				Emit( typeof( NarrowShift<,,,,,,,,,> ), Flag( unsigned ), Off, Off, Flag( unsigned ), lane, upper, shape, D, N, K );
			}
			else
			{
				Emit( typeof( NarrowShift<,,,,,,,,,> ), sign, sign, Off, On, lane, upper, shape, D, N, K );
			}
			return;
		}

		if ( operation == 19 )
		{
			if ( !unsigned || size == 3 || scalar ) return;
			_inst.Imm = 8UL << (int)size;
			Emit( typeof( LengthenShift<,,,,,> ), Off, lane, Flag( wide ), D, N, K );
			return;
		}

		if ( operation is 2 or 6 )
		{
			if ( size == 3 || scalar ) return;
			Emit( typeof( PairLong<,,,,,> ), sign, Flag( operation == 6 ), lane, shape, D, N );
			return;
		}

		if ( size == 3 && (!wide && !scalar || (operation is 0 or 1 or 4 or 5)) ) return;
		if ( scalar && size != 3 && operation is not (3 or 7) ) return;
		Type element = operation switch
		{
			0 when !unsigned => Of( typeof( ReverseLanes<> ), lane ),
			0 when size < 2 => Of( typeof( ReverseLanes<> ), lane ),
			1 when !unsigned && size == 0 => Of( typeof( ReverseLanes<> ), lane ),
			3 => Of( typeof( SaturatingMixLane<> ), sign ),
			4 => unsigned ? typeof( CountZerosLane ) : typeof( CountSignsLane ),
			5 when !unsigned && size == 0 => typeof( CountOnes ),
			5 when unsigned && size == 0 => Bitwise( typeof( NotBits ) ),
			5 when unsigned && size == 1 => typeof( ReverseBitsLane ),
			7 => unsigned ? typeof( SaturatingNeg ) : typeof( SaturatingAbs ),
			8 => Of( unsigned ? typeof( AtLeastLane<> ) : typeof( GreaterLane<> ), On ),
			9 => unsigned ? Of( typeof( Swapped<> ), Of( typeof( AtLeastLane<> ), On ) ) : typeof( EqualLane ),
			10 when !unsigned => Of( typeof( Swapped<> ), Of( typeof( GreaterLane<> ), On ) ),
			11 => unsigned ? typeof( NegLane ) : typeof( AbsLane ),
			_ => null,
		};
		if ( element == null ) return;
		if ( operation == 0 ) lane = unsigned ? typeof( LaneS ) : typeof( LaneD );
		else if ( operation == 1 ) lane = typeof( LaneH );
		else if ( operation == 5 && unsigned && size == 1 ) lane = typeof( LaneB );
		EmitEach( element, lane, shape, Constants );
	}

	private void DecodeFloatTwoRegister( uint operation, bool unsigned, bool wide, bool scalar, Type shape )
	{
		bool is64 = Bit( 22 );
		bool high = Bit( 23 );
		Type lane = is64 ? typeof( LaneD ) : typeof( LaneS );
		if ( (operation is 22 or 23) && !high )
		{
			Type upper = Flag( wide && !scalar );
			Type narrow = is64 ? typeof( LaneS ) : typeof( LaneH );
			if ( operation == 22 && !unsigned && !scalar )
				Emit( typeof( ConvertNarrower<,,,,> ), Constant( (ulong)(is64 ? FloatFormat.DoubleToSingle : FloatFormat.SingleToHalf) ), narrow, upper, D, N );
			else if ( operation == 23 && !unsigned && !scalar )
				Emit( typeof( ConvertLonger<,,,,> ), Constant( (ulong)(is64 ? FloatFormat.SingleToDouble : FloatFormat.HalfToSingle) ), narrow, upper, D, N );
			else if ( operation == 22 && unsigned && is64 && scalar )
				Emit( typeof( ConvertScalar<,,> ), Constant( (ulong)FloatFormat.DoubleToSingleOdd ), D, N );
			else if ( operation == 22 && unsigned && is64 )
				Emit( typeof( ConvertNarrower<,,,,> ), Constant( (ulong)FloatFormat.DoubleToSingleOdd ), typeof( LaneS ), upper, D, N );
			return;
		}

		if ( is64 && !wide && !scalar ) return;
		uint key = (unsigned ? 64u : 0) | (high ? 32u : 0) | operation;
		Type sign = Signs( unsigned );
		Type element = key switch
		{
			32 + 12 => Test( FloatTest.Greater ),
			32 + 13 => Test( FloatTest.Equal ),
			32 + 14 => Test( FloatTest.Less ),
			96 + 12 => Test( FloatTest.AtLeast ),
			96 + 13 => Test( FloatTest.AtMost ),
			32 + 15 when !scalar => typeof( FloatAbs ),
			96 + 15 when !scalar => typeof( FloatNeg ),
			24 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Even ) ),
			25 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Down ) ),
			32 + 24 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Up ) ),
			32 + 25 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Zero ) ),
			64 + 24 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Away ) ),
			64 + 25 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Current ) ),
			96 + 25 when !scalar => Of( typeof( FloatRound<> ), Mode( Rounding.Current ) ),
			26 or 64 + 26 => Of( typeof( FloatToInteger<,> ), Mode( Rounding.Even ), sign ),
			27 or 64 + 27 => Of( typeof( FloatToInteger<,> ), Mode( Rounding.Down ), sign ),
			28 or 64 + 28 => Of( typeof( FloatToInteger<,> ), Mode( Rounding.Away ), sign ),
			32 + 26 or 96 + 26 => Of( typeof( FloatToInteger<,> ), Mode( Rounding.Up ), sign ),
			32 + 27 or 96 + 27 => Of( typeof( FloatToInteger<,> ), Mode( Rounding.Zero ), sign ),
			29 or 64 + 29 => Of( typeof( IntegerToFloat<> ), sign ),
			32 + 28 when !is64 && !scalar => typeof( UnsignedReciprocal ),
			96 + 28 when !is64 && !scalar => typeof( UnsignedReciprocalRoot ),
			32 + 29 => typeof( FloatReciprocal ),
			96 + 29 => typeof( FloatReciprocalRoot ),
			32 + 31 when scalar => typeof( FloatReciprocalExponent ),
			96 + 31 when !scalar => typeof( FloatRoot ),
			_ => null,
		};
		if ( element != null )
			EmitEach( element, lane, shape, Constants );
	}

	private void DecodeAcross( bool wide )
	{
		uint operation = Bits( 12, 5 );
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		if ( operation is 12 or 15 )
		{
			if ( !unsigned || !wide || Bit( 22 ) ) return;
			Emit( typeof( AcrossPairs<,,,> ), Max( Bit( 23 ), operation == 12 ), typeof( LaneS ), D, N );
			return;
		}

		if ( size == 3 || size == 2 && !wide ) return;
		Type lane = LaneTypes[size];
		Type sign = Signs( unsigned );
		if ( operation == 3 )
		{
			Emit( typeof( AcrossLong<,,,,> ), sign, lane, ShapeOf( wide ), D, N );
			return;
		}

		Type element = operation switch
		{
			10 => Of( typeof( MaxLane<> ), sign ),
			26 => Of( typeof( MinLane<> ), sign ),
			27 when !unsigned => typeof( AddLane ),
			_ => null,
		};
		if ( element != null )
			Emit( typeof( Across<,,,,> ), element, lane, ShapeOf( wide ), D, N );
	}

	private void DecodeAes()
	{
		uint operation = Bits( 12, 5 );
		if ( operation is 4 or 5 ) Emit( typeof( AesRound<,,> ), Flag( operation == 5 ), D, N );
		else if ( operation is 6 or 7 ) Emit( typeof( AesMix<,,> ), Flag( operation == 7 ), D, N );
	}

	private void DecodeScalarVector()
	{
		if ( Bit( 31 ) ) return;
		uint size = Bits( 22, 2 );
		bool unsigned = Bit( 29 );
		if ( Bit( 24 ) )
		{
			if ( !Bit( 10 ) ) DecodeByElement( false, true );
			else if ( !Bit( 23 ) ) DecodeShiftImmediate( false, true );
			return;
		}

		if ( Bit( 21 ) )
		{
			if ( Bit( 10 ) ) DecodeThreeSame( false, true );
			else if ( !Bit( 11 ) ) DecodeThreeDifferent( false, true );
			else if ( Bits( 17, 4 ) == 0 ) DecodeTwoRegister( false, true );
			else if ( Bits( 17, 4 ) == 8 ) DecodeScalarPairwise();
			else if ( Bits( 17, 4 ) == 4 && size == 0 && !unsigned ) DecodeShaTwo();
			return;
		}

		if ( size != 0 || unsigned || Bit( 15 ) ) return;
		if ( Bit( 10 ) )
		{
			if ( Bits( 11, 4 ) != 0 || Bits( 16, 4 ) == 0 ) return;
			int scale = System.Numerics.BitOperations.TrailingZeroCount( Bits( 16, 5 ) );
			_inst.Imm = Bits( 16, 5 ) >> (scale + 1);
			Emit( typeof( Duplicate<,,,> ), LaneTypes[scale], typeof( Scalar ), D, Of( typeof( ElementOf<,> ), N, K ) );
		}
		else if ( !Bit( 11 ) )
		{
			DecodeShaThree();
		}
	}

	private void DecodeScalarPairwise()
	{
		uint operation = Bits( 12, 5 );
		bool unsigned = Bit( 29 );
		if ( operation == 27 && !unsigned && Bits( 22, 2 ) == 3 )
		{
			Emit( typeof( Pairwise<,,,,,> ), typeof( AddLane ), typeof( LaneD ), typeof( Scalar ), D, N, M );
			return;
		}

		if ( !unsigned ) return;
		Type element = operation switch
		{
			12 => Max( Bit( 23 ), true ),
			13 when !Bit( 23 ) => typeof( FloatAdd ),
			15 => Max( Bit( 23 ), false ),
			_ => null,
		};
		if ( element != null )
			Emit( typeof( Pairwise<,,,,,> ), element, Bit( 22 ) ? typeof( LaneD ) : typeof( LaneS ), typeof( Scalar ), D, N, M );
	}

	private void DecodeShaTwo()
	{
		uint operation = Bits( 12, 5 );
		if ( operation == 0 ) Emit( typeof( Sha1Rotate<,> ), D, N );
		else if ( operation == 1 ) Emit( typeof( Sha1Schedule1<,> ), D, N );
		else if ( operation == 2 ) Emit( typeof( Sha256Schedule0<,> ), D, N );
	}

	private void DecodeShaThree()
	{
		uint operation = Bits( 12, 3 );
		if ( operation < 3 ) Emit( typeof( Sha1Hash<,,,> ), Constant( (ulong)operation ), D, N, M );
		else if ( operation == 3 ) Emit( typeof( Sha1Schedule0<,,> ), D, N, M );
		else if ( operation is 4 or 5 ) Emit( typeof( Sha256Hash<,,,> ), Flag( operation == 5 ), D, N, M );
		else if ( operation == 6 ) Emit( typeof( Sha256Schedule1<,,> ), D, N, M );
	}

	private void DecodeFloat()
	{
		bool is64 = Bit( 31 );
		uint type = Bits( 22, 2 );
		if ( Bit( 29 ) ) return;
		Type lane = type == 1 ? typeof( LaneD ) : typeof( LaneS );
		if ( Bit( 24 ) )
		{
			if ( is64 || type > 1 ) return;
			bool negate = Bit( 21 );
			bool subtract = Bit( 15 );
			Emit( typeof( FloatMulAdd4<,,,,,,> ), Flag( negate != subtract ), Flag( negate ), lane, D, N, M, A );
			return;
		}

		if ( !Bit( 21 ) )
		{
			if ( type > 1 || Bits( 16, 5 ) is not (2 or 3 or 24 or 25) || !is64 && !Bit( 15 ) ) return;
			_inst.Imm = 64 - Bits( 10, 6 );
			Type sign = Signs( Bit( 16 ) );
			if ( Bit( 20 ) )
			{
				_inst.D = Zero( _inst.D );
				Emit( typeof( FloatToRegister<,,,,,,> ), Mode( Rounding.Zero ), sign, Size( is64 ), lane, D, N, K );
			}
			else
			{
				_inst.N = Zero( _inst.N );
				Emit( typeof( RegisterToFloat<,,,,,> ), sign, Size( is64 ), lane, D, N, K );
			}
			return;
		}

		if ( Bits( 10, 6 ) == 0 )
		{
			DecodeFloatInteger( is64, type, lane );
			return;
		}

		if ( is64 ) return;
		Type condition = Condition( Bits( 12, 4 ) );
		switch ( Bits( 10, 2 ) )
		{
			case 1:
				if ( type > 1 ) return;
				_inst.Imm = Bits( 0, 4 );
				_inst.ReadsFlags = _inst.WritesFlags = true;
				Emit( typeof( FloatTestIf<,,,,> ), lane, condition, N, M, K );
				return;
			case 2:
				DecodeFloatBinary( type, lane );
				return;
			case 3:
				if ( type > 1 ) return;
				_inst.ReadsFlags = true;
				Emit( typeof( FloatSelect<,,,,> ), lane, condition, D, N, M );
				return;
		}

		if ( Bit( 12 ) )
		{
			if ( type > 1 || Bits( 5, 5 ) != 0 ) return;
			_inst.Imm = ExpandFloat( Bits( 13, 8 ), type == 1 );
			Emit( typeof( SetVector<,,> ), typeof( Shape64 ), D, K );
		}
		else if ( Bit( 13 ) )
		{
			if ( type > 1 || Bits( 14, 2 ) != 0 || Bits( 0, 3 ) != 0 ) return;
			_inst.WritesFlags = true;
			_inst.Imm = 0;
			Emit( typeof( FloatTestFlags<,,> ), lane, N, Bit( 3 ) ? Constants : Lanes );
		}
		else if ( Bit( 14 ) )
		{
			DecodeFloatUnary( type, lane );
		}
	}

	private void DecodeFloatInteger( bool is64, uint type, Type lane )
	{
		uint mode = Bits( 19, 2 );
		uint operation = Bits( 16, 3 );
		if ( (operation is 6 or 7) && (mode == 0 && type == (is64 ? 1u : 0u) || mode == 1 && type == 2 && is64) )
		{
			if ( operation == 6 )
			{
				_inst.D = Zero( _inst.D );
				Emit( typeof( MoveFromVector<,,,> ), Size( is64 ), D, N, Constant( (ulong)mode ) );
			}
			else
			{
				_inst.N = Zero( _inst.N );
				if ( mode == 1 ) Emit( typeof( MoveToVectorTop<,> ), D, N );
				else Emit( typeof( MoveToVector<,,> ), Size( is64 ), D, N );
			}
			return;
		}

		if ( type > 1 ) return;
		_inst.Imm = 0;
		Type sign = Signs( (operation & 1) != 0 );
		if ( (operation is 2 or 3) && mode == 0 )
		{
			_inst.N = Zero( _inst.N );
			Emit( typeof( RegisterToFloat<,,,,,> ), sign, Size( is64 ), lane, D, N, K );
		}
		else if ( operation < 2 || (operation is 4 or 5) && mode == 0 )
		{
			Rounding rounding = operation >= 4 ? Rounding.Away : mode switch { 0 => Rounding.Even, 1 => Rounding.Up, 2 => Rounding.Down, _ => Rounding.Zero };
			_inst.D = Zero( _inst.D );
			Emit( typeof( FloatToRegister<,,,,,,> ), Mode( rounding ), sign, Size( is64 ), lane, D, N, K );
		}
	}

	private void DecodeFloatBinary( uint type, Type lane )
	{
		if ( type > 1 ) return;
		Type element = Bits( 12, 4 ) switch
		{
			0 => typeof( FloatMul ),
			1 => typeof( FloatDiv ),
			2 => typeof( FloatAdd ),
			3 => typeof( FloatSub ),
			4 => Max( false, false ),
			5 => Max( true, false ),
			6 => Max( false, true ),
			7 => Max( true, true ),
			8 => typeof( FloatMulNeg ),
			_ => null,
		};
		if ( element == null ) return;
		if ( element.IsAssignableTo( typeof( IScalarFloat ) ) )
			Emit( typeof( ScalarFloat<,,,,> ), element, lane, D, N, M );
		else
			EmitEach( element, lane, typeof( Scalar ), Lanes );
	}

	private void DecodeFloatUnary( uint type, Type lane )
	{
		uint operation = Bits( 15, 6 );
		if ( operation is 4 or 5 or 7 )
		{
			FloatFormat? format = (type, operation) switch
			{
				(0, 5) => FloatFormat.SingleToDouble,
				(0, 7) => FloatFormat.SingleToHalf,
				(1, 4) => FloatFormat.DoubleToSingle,
				(1, 7) => FloatFormat.DoubleToHalf,
				(3, 4) => FloatFormat.HalfToSingle,
				(3, 5) => FloatFormat.HalfToDouble,
				_ => null,
			};
			if ( format != null )
				Emit( typeof( ConvertScalar<,,> ), Constant( (ulong)format.Value ), D, N );
			return;
		}

		if ( type > 1 ) return;
		if ( operation == 3 )
		{
			Emit( typeof( ScalarFloat<,,,,> ), typeof( FloatRoot ), lane, D, N, N );
			return;
		}

		Type element = operation switch
		{
			0 => typeof( FloatCopy ),
			1 => typeof( FloatAbs ),
			2 => typeof( FloatNeg ),
			8 => Of( typeof( FloatRound<> ), Mode( Rounding.Even ) ),
			9 => Of( typeof( FloatRound<> ), Mode( Rounding.Up ) ),
			10 => Of( typeof( FloatRound<> ), Mode( Rounding.Down ) ),
			11 => Of( typeof( FloatRound<> ), Mode( Rounding.Zero ) ),
			12 => Of( typeof( FloatRound<> ), Mode( Rounding.Away ) ),
			14 or 15 => Of( typeof( FloatRound<> ), Mode( Rounding.Current ) ),
			_ => null,
		};
		if ( element != null )
			EmitEach( element, lane, typeof( Scalar ), Constants );
	}
}
