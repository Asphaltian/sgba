namespace Emulotl.Nds;

public sealed class CartRumblePak : GBACartCommon
{
	private ushort RumbleState;
	private bool _moved;

	public override uint Type => 0x202;

	public override void Reset()
	{
		RumbleState = 0;
		_moved = false;
	}

	public override void DoSavestate( Savestate file ) => file.Var( ref RumbleState );

	public override ushort ROMRead( uint addr ) => 0xFFFD;

	public override void ROMWrite( uint addr, ushort val )
	{
		if ( RumbleState == val )
			return;

		RumbleState = val;
		_moved = true;
	}

	public bool TakeMovement()
	{
		bool moved = _moved;
		_moved = false;
		return moved;
	}
}
