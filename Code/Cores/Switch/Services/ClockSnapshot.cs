using System.Buffers.Binary;
using System.Text;

namespace Emulotl.Switch;

public readonly struct ClockSnapshot
{
	private const uint DifferentSource = 116 | 102 << 9;
	private const int Size = 0xD0;
	private const int NetworkContextOffset = 0x20;
	private const int UserTimeOffset = 0x40;
	private const int NetworkTimeOffset = 0x48;
	private const int UserDateOffset = 0x50;
	private const int NetworkDateOffset = 0x58;
	private const int UserDetailsOffset = 0x60;
	private const int NetworkDetailsOffset = 0x78;
	private const int SteadyOffset = 0x90;
	private const int ZoneOffset = 0xA8;
	private const int CorrectedOffset = 0xCC;
	private const int TypeOffset = 0xCD;
	private const int SourceOffset = 16;

	public byte[] Data { get; }

	public long UserOffset => BinaryPrimitives.ReadInt64LittleEndian( Data );
	public Guid UserSource => new( Data.AsSpan( SourceOffset, 16 ) );
	public long NetworkTime => BinaryPrimitives.ReadInt64LittleEndian( Data.AsSpan( NetworkTimeOffset ) );
	public long SteadySeconds => BinaryPrimitives.ReadInt64LittleEndian( Data.AsSpan( SteadyOffset ) );
	public Guid SteadySource => new( Data.AsSpan( SteadyOffset + 8, 16 ) );
	public bool IsCorrected => Data[CorrectedOffset] != 0;

	public ClockSnapshot() => Data = new byte[Size];

	public ClockSnapshot( byte[] data )
	{
		Data = new byte[Size];
		data.AsSpan( 0, Math.Min( data.Length, Size ) ).CopyTo( Data );
	}

	public uint Take( SystemClock clock, ReadOnlySpan<byte> user, ReadOnlySpan<byte> network, byte type )
	{
		user.CopyTo( Data );
		network.CopyTo( Data.AsSpan( NetworkContextOffset ) );
		clock.WritePoint( Data.AsSpan( SteadyOffset, SystemClock.PointSize ) );
		Encoding.ASCII.GetBytes( clock.ZoneName, Data.AsSpan( ZoneOffset ) );
		Data[CorrectedOffset] = 1;
		Data[TypeOffset] = type;
		if ( UserSource != clock.Source )
			return DifferentSource;

		long userTime = UserOffset + clock.SteadySeconds;
		long networkTime = new Guid( network[SourceOffset..] ) == clock.Source ? BinaryPrimitives.ReadInt64LittleEndian( network ) + clock.SteadySeconds : 0;
		int offset = (int)clock.Offset.TotalSeconds;
		if ( !Calendar.IsInRange( userTime + offset ) || !Calendar.IsInRange( networkTime + offset ) )
			return Calendar.OutOfRange;

		BinaryPrimitives.WriteInt64LittleEndian( Data.AsSpan( UserTimeOffset ), userTime );
		BinaryPrimitives.WriteInt64LittleEndian( Data.AsSpan( NetworkTimeOffset ), networkTime );
		Calendar.Write( userTime, offset, clock.ZoneName, Data.AsSpan( UserDateOffset ), Data.AsSpan( UserDetailsOffset ) );
		Calendar.Write( networkTime, offset, clock.ZoneName, Data.AsSpan( NetworkDateOffset ), Data.AsSpan( NetworkDetailsOffset ) );
		return 0;
	}
}
