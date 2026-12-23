using System.Numerics;

namespace Emulotl.Nds;

public sealed partial class GPU
{
	public const int VRAMDirtyGranularity = 512;

	public readonly VRAMBitField[] VRAMDirty = CreateBankBitFields();
	public readonly VRAMTrackingSet VRAMDirty_ABG = new( 512 * 1024, 16 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_AOBJ = new( 256 * 1024, 16 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_BBG = new( 128 * 1024, 16 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_BOBJ = new( 128 * 1024, 16 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_ABGExtPal = new( 32 * 1024, 8 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_BBGExtPal = new( 32 * 1024, 8 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_AOBJExtPal = new( 8 * 1024, 8 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_BOBJExtPal = new( 8 * 1024, 8 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_Texture = new( 512 * 1024, 128 * 1024 );
	public readonly VRAMTrackingSet VRAMDirty_TexPal = new( 128 * 1024, 16 * 1024 );

	public readonly byte[] VRAMFlat_ABG = new byte[512 * 1024];
	public readonly byte[] VRAMFlat_BBG = new byte[128 * 1024];
	public readonly byte[] VRAMFlat_AOBJ = new byte[256 * 1024];
	public readonly byte[] VRAMFlat_BOBJ = new byte[128 * 1024];
	public readonly byte[] VRAMFlat_ABGExtPal = new byte[32 * 1024];
	public readonly byte[] VRAMFlat_BBGExtPal = new byte[32 * 1024];
	public readonly byte[] VRAMFlat_AOBJExtPal = new byte[8 * 1024];
	public readonly byte[] VRAMFlat_BOBJExtPal = new byte[8 * 1024];
	public readonly byte[] VRAMFlat_Texture = new byte[512 * 1024];
	public readonly byte[] VRAMFlat_TexPal = new byte[128 * 1024];

	public uint OAMDirty;
	public uint PaletteDirty;

	private static VRAMBitField[] CreateBankBitFields()
	{
		VRAMBitField[] banks = new VRAMBitField[9];
		for ( int i = 0; i < banks.Length; i++ )
			banks[i] = new VRAMBitField( 128 * 1024 / VRAMDirtyGranularity );
		return banks;
	}

	public void ResetVRAMCache()
	{
		foreach ( VRAMBitField bank in VRAMDirty )
			bank.Clear();

		VRAMDirty_ABG.Reset();
		VRAMDirty_BBG.Reset();
		VRAMDirty_AOBJ.Reset();
		VRAMDirty_BOBJ.Reset();
		VRAMDirty_ABGExtPal.Reset();
		VRAMDirty_BBGExtPal.Reset();
		VRAMDirty_AOBJExtPal.Reset();
		VRAMDirty_BOBJExtPal.Reset();
		VRAMDirty_Texture.Reset();
		VRAMDirty_TexPal.Reset();

		Array.Clear( VRAMFlat_ABG );
		Array.Clear( VRAMFlat_BBG );
		Array.Clear( VRAMFlat_AOBJ );
		Array.Clear( VRAMFlat_BOBJ );
		Array.Clear( VRAMFlat_ABGExtPal );
		Array.Clear( VRAMFlat_BBGExtPal );
		Array.Clear( VRAMFlat_AOBJExtPal );
		Array.Clear( VRAMFlat_BOBJExtPal );
		Array.Clear( VRAMFlat_Texture );
		Array.Clear( VRAMFlat_TexPal );

		OAMDirty = 0x3;
		PaletteDirty = 0x5F;
	}

	public bool MakeVRAMFlat_ABGCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_ABG, VRAMMap_ABG, dirty, 14 );
	public bool MakeVRAMFlat_BBGCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_BBG, VRAMMap_BBG, dirty, 14 );
	public bool MakeVRAMFlat_AOBJCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_AOBJ, VRAMMap_AOBJ, dirty, 14 );
	public bool MakeVRAMFlat_BOBJCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_BOBJ, VRAMMap_BOBJ, dirty, 14 );
	public bool MakeVRAMFlat_ABGExtPalCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_ABGExtPal, VRAMMap_ABGExtPal, dirty, 13 );
	public bool MakeVRAMFlat_BBGExtPalCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_BBGExtPal, VRAMMap_BBGExtPal, dirty, 13 );
	public bool MakeVRAMFlat_AOBJExtPalCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_AOBJExtPal, VRAMMap_AOBJExtPal, dirty, 13 );
	public bool MakeVRAMFlat_BOBJExtPalCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_BOBJExtPal, VRAMMap_BOBJExtPal, dirty, 13 );
	public bool MakeVRAMFlat_TextureCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_Texture, VRAMMap_Texture, dirty, 17 );
	public bool MakeVRAMFlat_TexPalCoherent( VRAMBitField dirty ) => CopyLinearVRAM( VRAMFlat_TexPal, VRAMMap_TexPal, dirty, 14 );

	private bool CopyLinearVRAM( byte[] flat, uint[] mappings, VRAMBitField dirty, int mappingShift )
	{
		bool change = false;

		for ( int entry = 0; entry < dirty.Data.Length; entry++ )
		{
			ulong bits = dirty.Data[entry];
			while ( bits != 0 )
			{
				int offset = (entry * 64 + BitOperations.TrailingZeroCount( bits )) * VRAMDirtyGranularity;
				bits &= bits - 1;

				CopyVRAMBlock( flat, offset, mappings[offset >> mappingShift] );
				change = true;
			}
		}

		return change;
	}

	private void CopyVRAMBlock( byte[] flat, int offset, uint mask )
	{
		if ( mask == 0 )
		{
			Array.Clear( flat, offset, VRAMDirtyGranularity );
			return;
		}

		int num = BitOperations.TrailingZeroCount( mask );
		Array.Copy( VRAM[num], (int)((uint)offset & VRAMMask[num]), flat, offset, VRAMDirtyGranularity );

		mask &= mask - 1;
		while ( mask != 0 )
		{
			num = BitOperations.TrailingZeroCount( mask );
			mask &= mask - 1;

			byte[] bank = VRAM[num];
			int src = (int)((uint)offset & VRAMMask[num]);
			for ( int i = 0; i < VRAMDirtyGranularity; i++ )
				flat[offset + i] |= bank[src + i];
		}
	}
}
