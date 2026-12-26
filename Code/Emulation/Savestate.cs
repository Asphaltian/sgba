using System.Buffers.Binary;

namespace Emulotl;

public sealed class Savestate
{
	public delegate void EntryState<T>( Savestate file, ref T entry );

	private const uint Magic = 0x53444E45;
	private const ushort VersionMajor = 1;
	private const ushort VersionMinor = 1;
	private const int HeaderSize = 16;
	private const int SectionHeaderSize = 16;
	private const int NoSection = -1;

	private byte[] _buffer;
	private int _offset;
	private int _section = NoSection;

	private readonly ushort _minor = VersionMinor;

	public bool Saving { get; }

	public Savestate( int capacity )
	{
		Saving = true;
		_buffer = new byte[capacity];
		BinaryPrimitives.WriteUInt32LittleEndian( _buffer, Magic );
		BinaryPrimitives.WriteUInt16LittleEndian( _buffer.AsSpan( 4 ), VersionMajor );
		BinaryPrimitives.WriteUInt16LittleEndian( _buffer.AsSpan( 6 ), VersionMinor );
	}

	public Savestate( byte[] data )
	{
		_buffer = data;
		if ( data.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian( data ) != Magic )
			throw new InvalidOperationException( "Invalid suspend point." );
		if ( BinaryPrimitives.ReadUInt16LittleEndian( data.AsSpan( 4 ) ) != VersionMajor || BinaryPrimitives.ReadUInt16LittleEndian( data.AsSpan( 6 ) ) > VersionMinor )
			throw new InvalidOperationException( "The suspend point was made by a different version." );
		if ( BinaryPrimitives.ReadInt32LittleEndian( data.AsSpan( 8 ) ) != data.Length )
			throw new InvalidOperationException( "The suspend point is incomplete." );

		_minor = BinaryPrimitives.ReadUInt16LittleEndian( data.AsSpan( 6 ) );
		_offset = HeaderSize;
	}

	public void Begin()
	{
		_offset = HeaderSize;
		_section = NoSection;
	}

	public bool IsAtLeast( ushort minor ) => _minor >= minor;

	public void Section( string magic )
	{
		if ( !Saving )
		{
			_offset = FindSection( magic );
			return;
		}

		CloseSection();
		_section = _offset;
		Reserve( SectionHeaderSize );
		BinaryPrimitives.WriteUInt32LittleEndian( _buffer.AsSpan( _offset ), PackMagic( magic ) );
		_offset += SectionHeaderSize;
	}

	public ReadOnlySpan<byte> Finish()
	{
		CloseSection();
		BinaryPrimitives.WriteInt32LittleEndian( _buffer.AsSpan( 8 ), _offset );
		return _buffer.AsSpan( 0, _offset );
	}

	public void Var( ref byte var )
	{
		Reserve( 1 );
		if ( Saving ) _buffer[_offset] = var;
		else var = _buffer[_offset];
		_offset++;
	}

	public void Var( ref ushort var )
	{
		Reserve( 2 );
		if ( Saving ) BinaryPrimitives.WriteUInt16LittleEndian( _buffer.AsSpan( _offset ), var );
		else var = BinaryPrimitives.ReadUInt16LittleEndian( _buffer.AsSpan( _offset ) );
		_offset += 2;
	}

	public void Var( ref uint var )
	{
		Reserve( 4 );
		if ( Saving ) BinaryPrimitives.WriteUInt32LittleEndian( _buffer.AsSpan( _offset ), var );
		else var = BinaryPrimitives.ReadUInt32LittleEndian( _buffer.AsSpan( _offset ) );
		_offset += 4;
	}

	public void Var( ref ulong var )
	{
		Reserve( 8 );
		if ( Saving ) BinaryPrimitives.WriteUInt64LittleEndian( _buffer.AsSpan( _offset ), var );
		else var = BinaryPrimitives.ReadUInt64LittleEndian( _buffer.AsSpan( _offset ) );
		_offset += 8;
	}

	public void Var( ref short var )
	{
		ushort val = (ushort)var;
		Var( ref val );
		var = (short)val;
	}

	public void Var( ref int var )
	{
		uint val = (uint)var;
		Var( ref val );
		var = (int)val;
	}

	public void Var( ref long var )
	{
		ulong val = (ulong)var;
		Var( ref val );
		var = (long)val;
	}

	public void Var( ref bool var )
	{
		byte val = var ? (byte)1 : (byte)0;
		Var( ref val );
		var = val != 0;
	}

	public void VarArray( Array data )
	{
		int length = Buffer.ByteLength( data );
		Reserve( length );
		if ( Saving ) Buffer.BlockCopy( data, 0, _buffer, _offset, length );
		else Buffer.BlockCopy( _buffer, _offset, data, 0, length );
		_offset += length;
	}

	private void Reserve( int length )
	{
		if ( _offset + length <= _buffer.Length )
			return;
		if ( !Saving )
			throw new InvalidOperationException( "The suspend point is incomplete." );

		Array.Resize( ref _buffer, _buffer.Length * 2 + length );
	}

	private void CloseSection()
	{
		if ( _section != NoSection )
			BinaryPrimitives.WriteInt32LittleEndian( _buffer.AsSpan( _section + 4 ), _offset - _section );
	}

	private int FindSection( string magic )
	{
		uint wanted = PackMagic( magic );
		for ( int offset = HeaderSize; offset + SectionHeaderSize <= _buffer.Length; )
		{
			if ( BinaryPrimitives.ReadUInt32LittleEndian( _buffer.AsSpan( offset ) ) == wanted )
				return offset + SectionHeaderSize;

			int length = BinaryPrimitives.ReadInt32LittleEndian( _buffer.AsSpan( offset + 4 ) );
			if ( length < SectionHeaderSize || length > _buffer.Length - offset )
				break;
			offset += length;
		}

		throw new InvalidOperationException( $"The suspend point has no {magic} section." );
	}

	private static uint PackMagic( string magic ) => magic[0] | ((uint)magic[1] << 8) | ((uint)magic[2] << 16) | ((uint)magic[3] << 24);
}
