namespace Emulotl.Nds;

public abstract class GBACartCommon
{
	public abstract uint Type { get; }

	public abstract void Reset();
	public abstract void DoSavestate( Savestate file );
	public abstract ushort ROMRead( uint addr );
	public abstract void ROMWrite( uint addr, ushort val );
}
