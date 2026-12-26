namespace Emulotl.Gb;

public static class Register
{
	public const int JOYP = 0x00;
	public const int SB = 0x01;
	public const int SC = 0x02;
	public const int DIV = 0x04;
	public const int TIMA = 0x05;
	public const int TMA = 0x06;
	public const int TAC = 0x07;
	public const int IF = 0x0F;
	public const int NR10 = 0x10;
	public const int NR11 = 0x11;
	public const int NR12 = 0x12;
	public const int NR13 = 0x13;
	public const int NR14 = 0x14;
	public const int NR21 = 0x16;
	public const int NR22 = 0x17;
	public const int NR23 = 0x18;
	public const int NR24 = 0x19;
	public const int NR30 = 0x1A;
	public const int NR31 = 0x1B;
	public const int NR32 = 0x1C;
	public const int NR33 = 0x1D;
	public const int NR34 = 0x1E;
	public const int NR41 = 0x20;
	public const int NR42 = 0x21;
	public const int NR43 = 0x22;
	public const int NR44 = 0x23;
	public const int NR50 = 0x24;
	public const int NR51 = 0x25;
	public const int NR52 = 0x26;
	public const int WaveStart = 0x30;
	public const int WaveEnd = 0x3F;
	public const int LCDC = 0x40;
	public const int STAT = 0x41;
	public const int SCY = 0x42;
	public const int SCX = 0x43;
	public const int LY = 0x44;
	public const int LYC = 0x45;
	public const int DMA = 0x46;
	public const int BGP = 0x47;
	public const int OBP0 = 0x48;
	public const int OBP1 = 0x49;
	public const int WY = 0x4A;
	public const int WX = 0x4B;
	public const int KEY0 = 0x4C;
	public const int KEY1 = 0x4D;
	public const int VBK = 0x4F;
	public const int BANK = 0x50;
	public const int HDMA1 = 0x51;
	public const int HDMA2 = 0x52;
	public const int HDMA3 = 0x53;
	public const int HDMA4 = 0x54;
	public const int HDMA5 = 0x55;
	public const int RP = 0x56;
	public const int BGPI = 0x68;
	public const int BGPD = 0x69;
	public const int OBPI = 0x6A;
	public const int OBPD = 0x6B;
	public const int OPRI = 0x6C;
	public const int SVBK = 0x70;
	public const int PSWX = 0x72;
	public const int PSWY = 0x73;
	public const int PSW = 0x74;
	public const int PGB = 0x75;
	public const int PCM12 = 0x76;
	public const int PCM34 = 0x77;
}

public static class Interrupt
{
	public const byte VBlank = 1;
	public const byte Stat = 2;
	public const byte Timer = 4;
	public const byte Serial = 8;
	public const byte Joypad = 0x10;
	public const byte All = 0x1F;
}

public static class Lcdc
{
	public const byte Background = 1;
	public const byte Objects = 2;
	public const byte TallObjects = 4;
	public const byte BackgroundMap = 8;
	public const byte Tileset = 0x10;
	public const byte Window = 0x20;
	public const byte WindowMap = 0x40;
	public const byte Enable = 0x80;
}
