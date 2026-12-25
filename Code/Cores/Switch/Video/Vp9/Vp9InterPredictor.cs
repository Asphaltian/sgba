using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Emulotl.Switch;

public sealed class Vp9InterPredictor
{
	private const int LargestSize = 64;
	private const int Before = Vp9Tables.FilterTaps / 2 - 1;
	private const int Extra = Vp9Tables.FilterTaps - 1;
	private const int BorderStride = 80;
	private const int LargestLines = LargestSize * 2 + Vp9Tables.FilterTaps;
	private const int FilterShift = 7;
	private const int Bias = 128;
	private const ulong Rounding = ((Bias << FilterShift) + (1 << FilterShift - 1)) * Vp9Lanes.Ones;
	private const ulong Quotients = 0x01FF * Vp9Lanes.Ones;

	private readonly VideoPlane _border = CreatePlane( LargestSize + Extra + 1 );
	private readonly VideoPlane _lines = CreatePlane( LargestLines );

	private static VideoPlane CreatePlane( int height ) => new( new byte[BorderStride * height], BorderStride, height, BorderStride );

	public void Predict( VideoPlane source, int x, int y, Vp9Vector vector, int filter, in Vp9Area target )
	{
		int columnPhase = vector.Column & Vp9Reference.PositionMask;
		int rowPhase = vector.Row & Vp9Reference.PositionMask;
		x += vector.Column >> Vp9Reference.PositionBits;
		y += vector.Row >> Vp9Reference.PositionBits;

		int start = y * source.Stride + x;
		if ( x < Before || y < Before || x + target.Width + Extra - Before > source.Width || y + target.Height + Extra - Before > source.Height )
		{
			LoadBorder( source, x - Before, y - Before, target.Width + Extra, target.Height + Extra );
			source = _border;
			start = Before * BorderStride + Before;
		}

		if ( columnPhase != 0 && rowPhase != 0 )
		{
			Vp9Area lines = new( _lines.Pixels, 0, BorderStride, target.Width, target.Height + Extra, false );
			Filter( source, start - Before * source.Stride, 1, filter, columnPhase, lines );
			Filter( _lines, Before * BorderStride, BorderStride, filter, rowPhase, target );
		}
		else if ( columnPhase != 0 )
		{
			Filter( source, start, 1, filter, columnPhase, target );
		}
		else if ( rowPhase != 0 )
		{
			Filter( source, start, source.Stride, filter, rowPhase, target );
		}
		else
		{
			Copy( source, start, target );
		}
	}

	public void PredictScaled( in VideoPlane source, int x, int y, Vp9Vector phase, Vp9Vector step, int filter, in Vp9Area target )
	{
		byte[] lines = _lines.Pixels;
		int lineCount = ((target.Height - 1) * step.Row + phase.Row >> Vp9Reference.PositionBits) + Vp9Tables.FilterTaps;
		for ( int line = 0; line < lineCount; line++ )
		{
			int sourceLine = Math.Clamp( y - Before + line, 0, source.Height - 1 ) * source.Stride;
			for ( int column = 0, position = phase.Column; column < target.Width; column++, position += step.Column )
			{
				ReadOnlySpan<short> taps = GetTaps( filter, position & Vp9Reference.PositionMask );
				int first = x - Before + (position >> Vp9Reference.PositionBits);
				int sum = 0;
				for ( int tap = 0; tap < taps.Length; tap++ )
					sum += source.Pixels[sourceLine + Math.Clamp( first + tap, 0, source.Width - 1 )] * taps[tap];
				lines[line * BorderStride + column] = Round( sum );
			}
		}

		for ( int row = 0, position = phase.Row; row < target.Height; row++, position += step.Row )
		{
			ReadOnlySpan<short> taps = GetTaps( filter, position & Vp9Reference.PositionMask );
			int line = (position >> Vp9Reference.PositionBits) * BorderStride;
			Span<byte> pixels = target.Pixels.AsSpan( target.Start + row * target.Stride, target.Width );
			for ( int column = 0; column < pixels.Length; column++ )
			{
				int sum = 0;
				for ( int tap = 0; tap < taps.Length; tap++ )
					sum += lines[line + tap * BorderStride + column] * taps[tap];
				int value = Round( sum );
				pixels[column] = (byte)(target.IsSecond ? pixels[column] + value + 1 >> 1 : value);
			}
		}
	}

	private static ReadOnlySpan<short> GetTaps( int filter, int phase )
		=> Vp9Tables.Filters.AsSpan( (filter * Vp9Tables.FilterPhases + phase) * Vp9Tables.FilterTaps, Vp9Tables.FilterTaps );

	private static byte Round( int sum ) => (byte)Math.Clamp( sum + (1 << FilterShift - 1) >> FilterShift, 0, byte.MaxValue );

	private void LoadBorder( in VideoPlane source, int x, int y, int width, int height )
	{
		int left = Math.Clamp( -x, 0, width );
		int right = Math.Clamp( x + width - source.Width, 0, width );
		int inside = width - left - right;
		for ( int line = 0; line < height; line++ )
		{
			int row = Math.Clamp( y + line, 0, source.Height - 1 ) * source.Stride;
			Span<byte> target = _border.Pixels.AsSpan( line * BorderStride, width );
			target[..left].Fill( source.Pixels[row] );
			if ( inside > 0 )
				source.Pixels.AsSpan( row + x + left, inside ).CopyTo( target[left..] );
			target[(width - right)..].Fill( source.Pixels[row + source.Width - 1] );
		}
	}

	private static void Copy( in VideoPlane source, int start, in Vp9Area target )
	{
		int width = target.Width;
		int targetStart = target.Start;
		for ( int y = 0; y < target.Height; y++, start += source.Stride, targetStart += target.Stride )
		{
			if ( !target.IsSecond )
			{
				source.Pixels.AsSpan( start, width ).CopyTo( target.Pixels.AsSpan( targetStart, width ) );
				continue;
			}

			for ( int x = 0; x < width; x += sizeof( ulong ) )
				Store( target.Pixels, targetStart + x, Read( source.Pixels, start + x ), width, true );
		}
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static ulong Read( byte[] source, int position ) => BinaryPrimitives.ReadUInt64LittleEndian( source.AsSpan( position, sizeof( ulong ) ) );

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private static void Store( byte[] target, int position, ulong pixels, int width, bool isSecond )
	{
		if ( width == 4 )
		{
			Span<byte> narrow = target.AsSpan( position, sizeof( uint ) );
			if ( isSecond )
				pixels = Vp9Lanes.Average( BinaryPrimitives.ReadUInt32LittleEndian( narrow ), pixels );
			BinaryPrimitives.WriteUInt32LittleEndian( narrow, (uint)pixels );
			return;
		}

		Span<byte> wide = target.AsSpan( position, sizeof( ulong ) );
		if ( isSecond )
			pixels = Vp9Lanes.Average( BinaryPrimitives.ReadUInt64LittleEndian( wide ), pixels );
		BinaryPrimitives.WriteUInt64LittleEndian( wide, pixels );
	}

	private static void Filter( in VideoPlane source, int start, int step, int filter, int phase, in Vp9Area target )
	{
		byte[] input = source.Pixels;
		byte[] output = target.Pixels;
		int stride = source.Stride;
		int targetStart = target.Start;
		int targetStride = target.Stride;
		int width = target.Width;
		int height = target.Height;
		bool isSecond = target.IsSecond;
		ReadOnlySpan<short> taps = GetTaps( filter, phase );
		ulong tap0 = (ulong)taps[0];
		ulong tap1 = (ulong)taps[1];
		ulong tap2 = (ulong)taps[2];
		ulong tap3 = (ulong)taps[3];
		ulong tap4 = (ulong)taps[4];
		ulong tap5 = (ulong)taps[5];
		ulong tap6 = (ulong)taps[6];
		ulong tap7 = (ulong)taps[7];
		start -= Before * step;
		for ( int y = 0; y < height; y++, start += stride, targetStart += targetStride )
		{
			for ( int x = 0; x < width; x += sizeof( ulong ) )
			{
				int position = start + x;
				ulong pixels = Read( input, position );
				ulong even = (pixels & Vp9Lanes.Bytes) * tap0;
				ulong odd = (pixels >> 8 & Vp9Lanes.Bytes) * tap0;
				pixels = Read( input, position + step );
				even += (pixels & Vp9Lanes.Bytes) * tap1;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap1;
				pixels = Read( input, position + step * 2 );
				even += (pixels & Vp9Lanes.Bytes) * tap2;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap2;
				pixels = Read( input, position + step * 3 );
				even += (pixels & Vp9Lanes.Bytes) * tap3;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap3;
				pixels = Read( input, position + step * 4 );
				even += (pixels & Vp9Lanes.Bytes) * tap4;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap4;
				pixels = Read( input, position + step * 5 );
				even += (pixels & Vp9Lanes.Bytes) * tap5;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap5;
				pixels = Read( input, position + step * 6 );
				even += (pixels & Vp9Lanes.Bytes) * tap6;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap6;
				pixels = Read( input, position + step * 7 );
				even += (pixels & Vp9Lanes.Bytes) * tap7;
				odd += (pixels >> 8 & Vp9Lanes.Bytes) * tap7;

				even = Vp9Lanes.Clamp( even + Rounding >> FilterShift & Quotients, Bias );
				odd = Vp9Lanes.Clamp( odd + Rounding >> FilterShift & Quotients, Bias );
				Store( output, targetStart + x, even | odd << 8, width, isSecond );
			}
		}
	}
}
