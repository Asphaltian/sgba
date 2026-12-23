using System.Numerics;

namespace Emulotl.Nds;

public sealed class VRAMTrackingSet
{
	private const ushort Unmapped = 0x8000;

	public readonly VRAMBitField Dirty;

	private readonly uint[] Mapping;
	private readonly int MappingGranularity;
	private readonly uint VRAMBitsPerMapping;

	public VRAMTrackingSet( int size, int mappingGranularity )
	{
		Mapping = new uint[size / mappingGranularity];
		MappingGranularity = mappingGranularity;
		VRAMBitsPerMapping = (uint)(mappingGranularity / GPU.VRAMDirtyGranularity);
		Dirty = new VRAMBitField( size / GPU.VRAMDirtyGranularity );
	}

	public void Reset()
	{
		Array.Fill( Mapping, Unmapped );
		Dirty.Clear();
	}

	public VRAMBitField DeriveState( uint[] currentMappings, GPU gpu )
	{
		Dirty.Clear();

		uint banksToBeZeroed = 0;
		for ( int i = 0; i < Mapping.Length; i++ )
		{
			banksToBeZeroed |= currentMappings[i];

			if ( currentMappings[i] != Mapping[i] )
			{
				Dirty.SetRange( (uint)i * VRAMBitsPerMapping, VRAMBitsPerMapping );
				Mapping[i] = currentMappings[i];
				continue;
			}

			uint mapping = Mapping[i];
			while ( mapping != 0 )
			{
				int num = BitOperations.TrailingZeroCount( mapping );
				mapping &= mapping - 1;

				ulong[] bank = gpu.VRAMDirty[num].Data;
				if ( MappingGranularity == 16 * 1024 )
				{
					int src = i & (int)(GPU.VRAMMask[num] >> 14);
					ulong dirty = (bank[src >> 1] >> ((src & 1) * 32)) & 0xFFFFFFFF;
					Dirty.Data[i >> 1] |= dirty << ((i & 1) * 32);
				}
				else if ( MappingGranularity == 8 * 1024 )
				{
					int src = i & (int)(GPU.VRAMMask[num] >> 13);
					ulong dirty = (bank[src >> 2] >> ((src & 3) * 16)) & 0xFFFF;
					Dirty.Data[i >> 2] |= dirty << ((i & 3) * 16);
				}
				else
				{
					Dirty.Data[i * 4 + 0] |= bank[0];
					Dirty.Data[i * 4 + 1] |= bank[1];
					Dirty.Data[i * 4 + 2] |= bank[2];
					Dirty.Data[i * 4 + 3] |= bank[3];
				}
			}
		}

		while ( banksToBeZeroed != 0 )
		{
			gpu.VRAMDirty[BitOperations.TrailingZeroCount( banksToBeZeroed )].Clear();
			banksToBeZeroed &= banksToBeZeroed - 1;
		}

		return Dirty;
	}
}
