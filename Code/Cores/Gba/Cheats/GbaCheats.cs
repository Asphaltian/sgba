using System.Buffers.Binary;

namespace Emulotl.Gba;

public sealed class GbaCheats( Gba gba ) : ICheatDevice
{
	private const ushort Breakpoint = 0xBE00;
	private const uint RomMask = 0x01FFFFFF;

	private readonly List<GbaCheatSet> _sets = [];
	private readonly Stack<(int Offset, byte Value)> _originals = new();
	private readonly Dictionary<uint, ushort> _hooks = [];

	public CheatKind Classify( string code ) => GbaCheatSet.Parse( code, null ) switch
	{
		null => CheatKind.Unusable,
		{ IsEmpty: true } => CheatKind.Master,
		_ => CheatKind.Cheat
	};

	public void Apply( IReadOnlyList<string> codes )
	{
		Restore();

		GbaCheatSet master = null;
		foreach ( string code in codes )
		{
			if ( GbaCheatSet.Parse( code, master ) is not { } set )
				continue;

			if ( set.IsEmpty )
				master = set;
			else
				_sets.Add( set );
		}

		foreach ( GbaCheatSet set in _sets )
		{
			foreach ( GbaCheatSet.RomPatch patch in set.Patches )
				Patch( patch.Address, patch.Width, patch.Value );
		}

		foreach ( GbaCheatSet set in _sets )
		{
			if ( set.Hook is { } hook )
				AddHook( hook );
		}
	}

	private void AddHook( uint address )
	{
		int offset = (int)(address & RomMask);
		if ( offset + 2 > gba.Memory.Rom.Length || _hooks.ContainsKey( address ) )
			return;

		_hooks[address] = BinaryPrimitives.ReadUInt16LittleEndian( gba.Memory.Rom.AsSpan( offset ) );
		Patch( address, 2, Breakpoint );
	}

	private void Patch( uint address, int width, uint value )
	{
		int offset = (int)(address & RomMask);
		byte[] rom = gba.Memory.Rom;
		if ( offset + width > rom.Length )
			return;

		for ( int i = 0; i < width; i++ )
		{
			_originals.Push( (offset + i, rom[offset + i]) );
			rom[offset + i] = (byte)(value >> (i * 8));
		}
	}

	private void Restore()
	{
		while ( _originals.TryPop( out (int Offset, byte Value) original ) )
			gba.Memory.Rom[original.Offset] = original.Value;

		_sets.Clear();
		_hooks.Clear();
	}

	public void EndFrame()
	{
		foreach ( GbaCheatSet set in _sets )
		{
			if ( !set.Hook.HasValue )
				set.Run( gba.Memory );
		}
	}

	public bool TryRunHook( uint address, out ushort opcode )
	{
		if ( !_hooks.TryGetValue( address, out opcode ) )
			return false;

		foreach ( GbaCheatSet set in _sets )
		{
			if ( set.Hook == address )
				set.Run( gba.Memory );
		}

		return true;
	}
}
