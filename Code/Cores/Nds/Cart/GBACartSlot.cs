namespace Emulotl.Nds;

public sealed class GBACartSlot
{
	private const uint BrowserGameCode = 0x524255;
	private const uint TitleCodeMask = 0xFFFFFF;

	public GBACartCommon Cart { get; private set; }
	public ushort OpenBusDecay { private get; set; }

	public void InsertFor( CartCommon game )
	{
		if ( game is null or CartHomebrew )
			Cart = null;
		else if ( (game.GameCode & TitleCodeMask) == BrowserGameCode )
			Cart = new CartRAMExpansion();
		else
			Cart = new CartRumblePak();

		Reset();
	}

	public void Reset() => Cart?.Reset();

	public void DoSavestate( Savestate file )
	{
		file.Section( "GBAC" );

		uint type = Cart?.Type ?? 0;
		uint savedType = type;
		file.Var( ref savedType );
		if ( savedType == type )
			Cart?.DoSavestate( file );
	}

	public ushort ROMRead( uint addr ) => Cart?.ROMRead( addr ) ?? (ushort)(((addr >> 1) & 0xFFFF) | OpenBusDecay);

	public void ROMWrite( uint addr, ushort val ) => Cart?.ROMWrite( addr, val );
}
