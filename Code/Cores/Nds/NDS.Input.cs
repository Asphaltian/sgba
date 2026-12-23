namespace Emulotl.Nds;

public sealed partial class NDS
{
	public uint KeyInput;
	public ushort[] KeyCnt = new ushort[2];
	public ushort RCnt;

	private void ResetInput()
	{
		KeyInput = 0x007F03FF;
		KeyCnt[0] = 0;
		KeyCnt[1] = 0;
		RCnt = 0;
	}

	private void CheckKeyIRQ( uint cpu, uint oldkey, uint newkey )
	{
		ushort cnt = KeyCnt[cpu];
		if ( (cnt & (1 << 14)) == 0 )
			return;

		uint mask = (uint)(cnt & 0x03FF);
		oldkey &= mask;
		newkey &= mask;

		bool oldmatch, newmatch;
		if ( (cnt & (1 << 15)) != 0 )
		{
			oldmatch = oldkey == 0;
			newmatch = newkey == 0;
		}
		else
		{
			oldmatch = oldkey != mask;
			newmatch = newkey != mask;
		}

		if ( !oldmatch && newmatch )
			SetIRQ( cpu, IRQ.Keypad );
	}

	private void SetKeyMask( uint mask )
	{
		uint keyLo = mask & 0x3FF;
		uint keyHi = (mask >> 10) & 0x3;

		uint oldkey = KeyInput;
		KeyInput &= 0xFFFCFC00;
		KeyInput |= keyLo | (keyHi << 16);

		CheckKeyIRQ( 0, oldkey, KeyInput );
		CheckKeyIRQ( 1, oldkey, KeyInput );
	}
}
