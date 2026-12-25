using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class CopyEngine( GpuChannel channel ) : GpuEngine
{
	private const int SemaphoreAddress = 0x90;
	private const int SemaphorePayload = 0x92;
	private const int LaunchMethod = 0xC0;
	private const int SourceAddress = 0x100;
	private const int TargetAddress = 0x102;
	private const int SourcePitch = 0x104;
	private const int TargetPitch = 0x105;
	private const int LineLength = 0x106;
	private const int LineCount = 0x107;
	private const int RemapConstant = 0x1C0;
	private const int RemapComponents = 0x1C2;
	private const int TargetSurface = 0x1C3;
	private const int SourceSurface = 0x1CA;
	private const byte PitchKind = 0x00;
	private const byte PlainPitchKind = 0xFD;

	private byte[] _row = new byte[0x1000];
	private byte[] _other = new byte[0x1000];

	public override void Write( int method, uint value )
	{
		Registers[method] = value;
		if ( method != LaunchMethod )
			return;

		if ( (value & 3) != 0 && Registers[LineLength] != 0 )
			Copy( value );
		uint semaphore = value >> 3 & 3;
		if ( semaphore == 1 )
			channel.Memory.Write32( Address( SemaphoreAddress ), Registers[SemaphorePayload] );
		else if ( semaphore == 2 )
			channel.WriteReport( Address( SemaphoreAddress ), Registers[SemaphorePayload] );
	}

	private void Copy( uint launch )
	{
		uint remap = Registers[RemapComponents];
		bool isRemapped = (launch & 1 << 10) != 0;
		int component = (int)(remap >> 16 & 3) + 1;
		int sourceSize = isRemapped ? component * ((int)(remap >> 20 & 3) + 1) : 1;
		int targetCount = (int)(remap >> 24 & 3) + 1;
		int targetSize = isRemapped ? component * targetCount : 1;
		int length = (int)Registers[LineLength];
		int lines = (launch & 1 << 9) != 0 ? (int)Registers[LineCount] : 1;
		Surface source = GetSurface( SourceSurface, SourcePitch, sourceSize, (launch & 1 << 7) != 0, lines );
		Surface target = GetSurface( TargetSurface, TargetPitch, targetSize, (launch & 1 << 8) != 0, lines );
		ulong from = Address( SourceAddress );
		ulong to = Address( TargetAddress );
		if ( lines == 1 && (launch & 1 << 9) == 0 )
		{
			source = new Surface( new BlockLayout( 0, 1 ), 0, 0, 0 );
			target = source;
			bool isTiled = IsTiled( to );
			if ( !isRemapped && IsTiled( from ) != isTiled )
			{
				CopyGobs( from, to, length, isTiled );
				return;
			}
		}

		bool isIdentity = !isRemapped || (remap & 0x7777 & (1 << targetCount * 4) - 1) == (0x3210 & (1 << targetCount * 4) - 1);
		if ( !channel.Renderer.TryCopy( channel.Memory, from, source, to, target, length * sourceSize, lines, isIdentity ) )
			CopyMemory( from, source, to, target, length, lines, isIdentity, sourceSize, targetSize, component );
	}

	private bool IsTiled( ulong address ) => channel.Memory.GetKind( address ) is not (PitchKind or PlainPitchKind);

	private void CopyGobs( ulong from, ulong to, int size, bool isTargetTiled )
	{
		ulong tiled = isTargetTiled ? to : from;
		int start = (int)(tiled & BlockLayout.GobSize - 1);
		int extent = start + size + BlockLayout.GobSize - 1 & -BlockLayout.GobSize;
		Reserve( extent );
		Span<byte> lines = _row.AsSpan( 0, size );
		Span<byte> gobs = _other.AsSpan( 0, extent );
		tiled -= (ulong)start;
		if ( isTargetTiled )
			channel.Memory.Read( from, lines );
		if ( !isTargetTiled || size != extent )
			channel.Memory.Read( tiled, gobs );

		for ( int at = 0, count; at < size; at += count )
		{
			int offset = start + at;
			count = Math.Min( BlockLayout.RunLength - (offset & BlockLayout.RunLength - 1), size - at );
			Span<byte> line = lines.Slice( at, count );
			Span<byte> run = gobs.Slice( (offset & -BlockLayout.GobSize) + BlockLayout.GetGobOffset( offset, offset >> 6 ), count );
			if ( isTargetTiled )
				line.CopyTo( run );
			else
				run.CopyTo( line );
		}

		channel.Memory.Write( isTargetTiled ? tiled : to, isTargetTiled ? gobs : lines );
	}

	private void CopyMemory( ulong from, in Surface source, ulong to, in Surface target, int length, int lines, bool isIdentity, int sourceSize, int targetSize, int component )
	{
		Reserve( length * Math.Max( sourceSize, targetSize ) );
		bool isBackwards = to > from && to < from + (ulong)length;
		if ( isBackwards && lines == 1 )
			Reserve( length * sourceSize );
		for ( int line = 0; line < lines; line++ )
		{
			Span<byte> row = _row.AsSpan( 0, length * sourceSize );
			channel.ReadRow( from, source.Layout, source.X, source.Y + line, source.Z, row );
			if ( !isIdentity )
			{
				Remap( row, _other, length, sourceSize, targetSize, component );
				row = _other.AsSpan( 0, length * targetSize );
			}

			channel.WriteRow( to, target.Layout, target.X, target.Y + line, target.Z, row );
		}
	}

	private void Reserve( int size )
	{
		if ( _row.Length >= size )
			return;

		_row = new byte[size];
		_other = new byte[size];
	}

	private void Remap( ReadOnlySpan<byte> source, Span<byte> target, int count, int sourceSize, int targetSize, int component )
	{
		Span<byte> constants = stackalloc byte[8];
		BinaryPrimitives.WriteUInt32LittleEndian( constants, Registers[RemapConstant] );
		BinaryPrimitives.WriteUInt32LittleEndian( constants[4..], Registers[RemapConstant + 1] );
		uint remap = Registers[RemapComponents];
		for ( int i = 0; i < count; i++ )
		{
			for ( int part = 0; part * component < targetSize; part++ )
			{
				int select = (int)(remap >> part * 4 & 7);
				Span<byte> to = target.Slice( i * targetSize + part * component, component );
				if ( select < 4 && (select + 1) * component <= sourceSize )
					source.Slice( i * sourceSize + select * component, component ).CopyTo( to );
				else if ( select is 4 or 5 )
					constants.Slice( (select - 4) * 4, component ).CopyTo( to );
			}
		}
	}

	private Surface GetSurface( int first, int pitch, int size, bool isLinear, int lines )
	{
		if ( isLinear )
			return new Surface( new BlockLayout( (int)Registers[pitch], lines ), 0, 0, 0 );

		uint block = Registers[first];
		uint origin = Registers[first + 5];
		BlockLayout layout = new( (int)Registers[first + 1] * size, (int)Registers[first + 2], (int)(block >> 4 & 15), (int)(block >> 8 & 15) );
		return new Surface( layout, (int)(origin & 0xFFFF) * size, (int)(origin >> 16), (int)Registers[first + 4] );
	}
}

public readonly record struct Surface( BlockLayout Layout, int X, int Y, int Z );
