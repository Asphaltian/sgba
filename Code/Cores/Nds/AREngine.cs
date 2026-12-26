using System.Globalization;
using System.Numerics;

namespace Emulotl.Nds;

public sealed class AREngine( NDS nds ) : ICheatDevice
{
	private readonly List<uint[]> _cheats = [];

	public CheatKind Classify( string code ) => TryParse( code, out _ ) ? CheatKind.Cheat : CheatKind.Unusable;

	public void Apply( IReadOnlyList<string> codes )
	{
		_cheats.Clear();
		foreach ( string code in codes )
		{
			if ( TryParse( code, out uint[] words ) )
				_cheats.Add( words );
		}
	}

	private static bool TryParse( string code, out uint[] words )
	{
		string[] parts = code.Split( ['+', ' '], StringSplitOptions.RemoveEmptyEntries );
		words = new uint[parts.Length];
		for ( int i = 0; i < parts.Length; i++ )
		{
			if ( parts[i].Length != 8 || !uint.TryParse( parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out words[i] ) )
				return false;
		}

		return parts.Length > 0 && parts.Length % 2 == 0;
	}

	public void HandleIRQ()
	{
		if ( (nds.IF[1] & nds.IE[1] & (1u << IRQ.VBlank)) == 0 )
			return;

		foreach ( uint[] cheat in _cheats )
			RunCheat( cheat );
	}

	private void RunCheat( uint[] code )
	{
		uint offset = 0;
		uint datareg = 0;
		bool cond = true;
		uint condstack = 0;

		int loopstart = 0;
		uint loopcount = 0;
		bool loopcond = true;
		uint loopcondstack = 0;

		uint c5count = 0;

		for ( int at = 0; at < code.Length; )
		{
			uint a = code[at++];
			uint b = code[at++];
			uint op = a >> 24;
			uint addr = a & 0x0FFFFFFF;

			if ( !cond && op is (< 0xD0 and not 0xC5) or > 0xD2 )
			{
				if ( op >> 4 == 0xE )
					at = SkipParameters( at, b, code.Length );
				continue;
			}

			switch ( op )
			{
				case <= 0x0F:
					nds.ARM7Write32( addr + offset, b );
					break;
				case <= 0x1F:
					nds.ARM7Write16( addr + offset, (ushort)b );
					break;
				case <= 0x2F:
					nds.ARM7Write8( addr + offset, (byte)b );
					break;
				case <= 0xAF:
					condstack = Push( condstack, cond );
					cond = Test( op >> 4, addr == 0 ? offset : addr, b );
					break;
				case <= 0xBF:
					offset = nds.ARM7Read32( addr + offset );
					break;

				case 0xC0:
					loopstart = at;
					loopcount = b;
					loopcond = cond;
					loopcondstack = condstack;
					break;
				case 0xC5:
					c5count++;
					if ( !cond )
						break;
					condstack = Push( condstack, cond );
					cond = (c5count & b & 0xFFFF) == b >> 16;
					break;
				case 0xC6:
					nds.ARM7Write32( b, offset );
					break;

				case 0xD0:
					cond = (condstack & 1) != 0;
					condstack >>= 1;
					break;
				case 0xD1:
					if ( loopcount > 0 )
					{
						loopcount--;
						at = loopstart;
					}
					else
					{
						cond = loopcond;
						condstack = loopcondstack;
					}
					break;
				case 0xD2:
					if ( loopcount > 0 )
					{
						loopcount--;
						at = loopstart;
					}
					else
					{
						offset = 0;
						datareg = 0;
						condstack = 0;
						cond = true;
					}
					break;
				case 0xD3:
					offset = b;
					break;
				case 0xD4:
					datareg = Compute( a & 0xFF, datareg, b );
					break;
				case 0xD5:
					datareg = b;
					break;
				case 0xD6:
					nds.ARM7Write32( b + offset, datareg );
					offset += 4;
					break;
				case 0xD7:
					nds.ARM7Write16( b + offset, (ushort)datareg );
					offset += 2;
					break;
				case 0xD8:
					nds.ARM7Write8( b + offset, (byte)datareg );
					offset += 1;
					break;
				case 0xD9:
					datareg = nds.ARM7Read32( b + offset );
					break;
				case 0xDA:
					datareg = nds.ARM7Read16( b + offset );
					break;
				case 0xDB:
					datareg = nds.ARM7Read8( b + offset );
					break;
				case 0xDC:
					offset += b;
					break;

				case >= 0xE0 and <= 0xEF:
					WriteParameters( addr + offset, code.AsSpan( at ), b );
					at = SkipParameters( at, b, code.Length );
					break;
				case >= 0xF0:
					Copy( offset, addr, b );
					break;

				default:
					Platform.Log( LogLevel.Warn, $"Bad Action Replay opcode: {a:X8} {b:X8}" );
					return;
			}
		}
	}

	private static uint Push( uint condstack, bool cond ) => (condstack << 1) | (cond ? 1u : 0u);

	private bool Test( uint kind, uint addr, uint b )
	{
		if ( kind <= 6 )
		{
			uint word = nds.ARM7Read32( addr );
			return kind switch
			{
				3 => b > word,
				4 => b < word,
				5 => b == word,
				_ => b != word
			};
		}

		uint half = ~(b >> 16) & nds.ARM7Read16( addr );
		uint value = b & 0xFFFF;
		return kind switch
		{
			7 => value > half,
			8 => value < half,
			9 => value == half,
			_ => value != half
		};
	}

	private static uint Compute( uint kind, uint datareg, uint b )
	{
		int shift = (int)(b & 0xFF);
		return kind switch
		{
			0x00 => datareg + b,
			0x01 => datareg | b,
			0x02 => datareg & b,
			0x03 => datareg ^ b,
			0x04 => shift > 31 ? 0 : datareg << shift,
			0x05 => shift > 31 ? 0 : datareg >> shift,
			0x06 => BitOperations.RotateRight( datareg, shift & 0x1F ),
			0x07 => (uint)((int)datareg >> Math.Min( shift, 31 )),
			0x08 => datareg * b,
			_ => datareg
		};
	}

	private static int SkipParameters( int at, uint bytes, int length )
		=> (int)Math.Min( at + ((long)bytes + 7) / 8 * 2, length );

	private void WriteParameters( uint addr, ReadOnlySpan<uint> words, uint bytes )
	{
		int count = (int)Math.Min( bytes, words.Length * sizeof( uint ) );
		int at = 0;
		for ( ; at + 4 <= count; at += 4 )
			nds.ARM7Write32( addr + (uint)at, words[at / 4] );
		for ( ; at < count; at++ )
			nds.ARM7Write8( addr + (uint)at, (byte)(words[at / 4] >> (at % 4 * 8)) );
	}

	private void Copy( uint source, uint target, uint bytes )
	{
		uint at = 0;
		for ( ; bytes - at >= 4; at += 4 )
			nds.ARM7Write32( target + at, nds.ARM7Read32( source + at ) );
		for ( ; at < bytes; at++ )
			nds.ARM7Write8( target + at, nds.ARM7Read8( source + at ) );
	}
}
