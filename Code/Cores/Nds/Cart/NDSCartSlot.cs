namespace Emulotl.Nds;

public sealed class NDSCartSlot
{
	private const uint SecureAreaID0 = 0x72636E65;
	private const uint SecureAreaID1 = 0x6A624F79;

	private readonly NDS NDS;

	public readonly CartInterface[] Interfaces;

	public uint CPUSelect { get; private set; }
	public CartCommon Cart { get; private set; }

	private ulong Key2_X;
	private ulong Key2_Y;

	private readonly uint[] Key1_KeyBuf = new uint[0x412];

	public NDSCartSlot( NDS nds )
	{
		NDS = nds;
		Interfaces = [new CartInterface( nds, this, 0 ), new CartInterface( nds, this, 1 )];
	}

	public void Reset()
	{
		Interfaces[0].Reset();
		Interfaces[1].Reset();

		Key2_X = 0;
		Key2_Y = 0;

		Cart?.Reset();
	}

	public void SetCart( CartCommon cart )
	{
		Cart = cart;
		if ( Cart == null )
			return;

		Cart.Reset();
		UpdateCartState();

		uint arm9base = Cart.ARM9ROMOffset;
		if ( arm9base < 0x4000 || arm9base >= 0x8000 )
			return;

		byte[] rom = Cart.ROM;
		if ( NDS.Read32( rom, arm9base ) != 0xE7FFDEFF || NDS.Read32( rom, arm9base + 0x10 ) == 0xE7FFDEFF )
			return;

		NDS.Write32( rom, arm9base, SecureAreaID0 );
		NDS.Write32( rom, arm9base + 4, SecureAreaID1 );

		Key1_InitKeycode( Cart.GameCode, 3, 2 );
		for ( uint i = 0; i < 0x800; i += 8 )
			Key1_EncryptAt( rom, arm9base + i );

		Key1_InitKeycode( Cart.GameCode, 2, 2 );
		Key1_EncryptAt( rom, arm9base );
	}

	public void SetupDirectBoot()
	{
		Interfaces[0].ROMCnt = 1 << 29;
		Interfaces[1].ROMCnt = 1 << 29;
		UpdateCartState();

		Cart?.SetupDirectBoot();
	}

	public void SetCPUSelect( uint sel )
	{
		CPUSelect = sel;

		if ( ((Interfaces[0].ROMCnt ^ Interfaces[1].ROMCnt) & (1 << 29)) != 0 )
			UpdateCartState();
	}

	public void UpdateCartState() => Cart?.SetResetState( (Interfaces[CPUSelect].ROMCnt & (1 << 29)) == 0 );

	public void ApplyKey2Seeds( ulong seed0, ulong seed1 )
	{
		Key2_X = 0;
		Key2_Y = 0;

		for ( int i = 0; i < 39; i++ )
		{
			if ( (seed0 & (1ul << i)) != 0 ) Key2_X |= 1ul << (38 - i);
			if ( (seed1 & (1ul << i)) != 0 ) Key2_Y |= 1ul << (38 - i);
		}
	}

	private static uint ByteSwap( uint v )
		=> (v >> 24) | ((v >> 8) & 0xFF00) | ((v << 8) & 0xFF0000) | (v << 24);

	private void Key1_Encrypt( ref uint data0, ref uint data1 )
	{
		uint y = data0;
		uint x = data1;

		for ( uint i = 0x0; i <= 0xF; i++ )
		{
			uint z = Key1_KeyBuf[i] ^ x;
			x = Key1_KeyBuf[0x012 + (z >> 24)];
			x += Key1_KeyBuf[0x112 + ((z >> 16) & 0xFF)];
			x ^= Key1_KeyBuf[0x212 + ((z >> 8) & 0xFF)];
			x += Key1_KeyBuf[0x312 + (z & 0xFF)];
			x ^= y;
			y = z;
		}

		data0 = x ^ Key1_KeyBuf[0x10];
		data1 = y ^ Key1_KeyBuf[0x11];
	}

	private void Key1_Decrypt( ref uint data0, ref uint data1 )
	{
		uint y = data0;
		uint x = data1;

		for ( uint i = 0x11; i >= 0x2; i-- )
		{
			uint z = Key1_KeyBuf[i] ^ x;
			x = Key1_KeyBuf[0x012 + (z >> 24)];
			x += Key1_KeyBuf[0x112 + ((z >> 16) & 0xFF)];
			x ^= Key1_KeyBuf[0x212 + ((z >> 8) & 0xFF)];
			x += Key1_KeyBuf[0x312 + (z & 0xFF)];
			x ^= y;
			y = z;
		}

		data0 = x ^ Key1_KeyBuf[0x1];
		data1 = y ^ Key1_KeyBuf[0x0];
	}

	private void Key1_ApplyKeycode( Span<uint> keycode, uint mod )
	{
		Key1_Encrypt( ref keycode[1], ref keycode[2] );
		Key1_Encrypt( ref keycode[0], ref keycode[1] );

		for ( uint i = 0; i <= 0x11; i++ )
			Key1_KeyBuf[i] ^= ByteSwap( keycode[(int)(i % mod)] );

		uint temp0 = 0, temp1 = 0;
		for ( uint i = 0; i <= 0x410; i += 2 )
		{
			Key1_Encrypt( ref temp0, ref temp1 );
			Key1_KeyBuf[i] = temp1;
			Key1_KeyBuf[i + 1] = temp0;
		}
	}

	public void Key1_InitKeycode( uint idcode, uint level, uint mod )
	{
		Array.Clear( Key1_KeyBuf );

		Span<uint> keycode = [idcode, idcode >> 1, idcode << 1];
		if ( level >= 1 ) Key1_ApplyKeycode( keycode, mod );
		if ( level >= 2 ) Key1_ApplyKeycode( keycode, mod );
		if ( level >= 3 )
		{
			keycode[1] <<= 1;
			keycode[2] >>= 1;
			Key1_ApplyKeycode( keycode, mod );
		}
	}

	private void Key1_EncryptAt( byte[] buf, uint offset )
	{
		uint data0 = NDS.Read32( buf, offset );
		uint data1 = NDS.Read32( buf, offset + 4 );
		Key1_Encrypt( ref data0, ref data1 );
		NDS.Write32( buf, offset, data0 );
		NDS.Write32( buf, offset + 4, data1 );
	}

	private void Key1_DecryptAt( byte[] buf, uint offset )
	{
		uint data0 = NDS.Read32( buf, offset );
		uint data1 = NDS.Read32( buf, offset + 4 );
		Key1_Decrypt( ref data0, ref data1 );
		NDS.Write32( buf, offset, data0 );
		NDS.Write32( buf, offset + 4, data1 );
	}

	public void Key1_DecryptCommand( byte[] cmd, byte[] output )
	{
		uint data0 = ByteSwap( NDS.Read32( cmd, 4 ) );
		uint data1 = ByteSwap( NDS.Read32( cmd, 0 ) );
		Key1_Decrypt( ref data0, ref data1 );
		NDS.Write32( output, 0, ByteSwap( data1 ) );
		NDS.Write32( output, 4, ByteSwap( data0 ) );
	}

	public void DecryptSecureArea( byte[] output )
	{
		Array.Copy( Cart.ROM, Cart.ARM9ROMOffset, output, 0, 0x800 );

		Key1_InitKeycode( Cart.GameCode, 2, 2 );
		Key1_DecryptAt( output, 0 );

		Key1_InitKeycode( Cart.GameCode, 3, 2 );
		for ( uint i = 0; i < 0x800; i += 8 )
			Key1_DecryptAt( output, i );

		if ( NDS.Read32( output, 0 ) == SecureAreaID0 && NDS.Read32( output, 4 ) == SecureAreaID1 )
		{
			NDS.Write32( output, 0, 0xE7FFDEFF );
			NDS.Write32( output, 4, 0xE7FFDEFF );
		}
		else
		{
			Platform.Log( LogLevel.Warn, "Secure area decryption failed" );
			for ( uint i = 0; i < 0x800; i += 4 )
				NDS.Write32( output, i, 0xE7FFDEFF );
		}
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "NDSC" );

		file.Var( ref Key2_X );
		file.Var( ref Key2_Y );

		uint cpuSelect = CPUSelect;
		file.Var( ref cpuSelect );
		CPUSelect = cpuSelect;

		foreach ( CartInterface cartInterface in Interfaces )
			cartInterface.DoSavestate( file );

		Cart.DoSavestate( file );
	}
}
