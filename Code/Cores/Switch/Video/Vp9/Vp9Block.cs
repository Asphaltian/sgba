namespace Emulotl.Switch;

public enum Vp9Mode : byte
{
	Flat,
	Vertical,
	Horizontal,
	DownLeft,
	DownRight,
	VerticalRight,
	HorizontalDown,
	HorizontalUp,
	VerticalLeft,
	Gradient,
	Nearest,
	Near,
	Still,
	New,
}

public enum Vp9Partition
{
	None,
	Horizontal,
	Vertical,
	Split,
}

public readonly record struct Vp9Vector( short Row, short Column )
{
	private const int PreciseLimit = 64;

	public bool IsShort => Math.Abs( (int)Row ) < PreciseLimit && Math.Abs( (int)Column ) < PreciseLimit;

	public Vp9Vector Negate() => new( (short)-Row, (short)-Column );

	public Vp9Vector Reduce( bool isPrecise )
		=> isPrecise && IsShort ? this : new Vp9Vector( (short)(Row - (Row & 1) * Math.Sign( Row )), (short)(Column - (Column & 1) * Math.Sign( Column )) );
}

public struct Vp9Block
{
	private const int Square = 0;
	private const int Tall = 1;
	private const int Wide = 2;

	public byte Size;
	public byte Transform;
	public byte Filter;
	public byte Segment;
	public Vp9Mode Mode;
	public Vp9Mode ChromaMode;
	public bool IsSkipped;
	public bool IsSegmentPredicted;
	public sbyte FirstReference;
	public sbyte SecondReference;
	public Vp9Vector First;
	public Vp9Vector Second;
	public uint SplitModes;

	public readonly bool IsSplit => Size <= Wide;
	public readonly bool HasColumns => Size is Square or Tall;
	public readonly bool HasRows => Size is Square or Wide;
	public readonly bool IsInter => FirstReference > 0;
	public readonly bool IsCompound => SecondReference > 0;

	public readonly bool Uses( int reference ) => FirstReference == reference || SecondReference == reference;

	public readonly int GetSource( int part ) => part & (HasColumns ? 3 : 2) & (HasRows ? 3 : 1);

	public readonly Vp9Mode GetMode( int part ) => (Vp9Mode)(SplitModes >> part * 8 & 0xFF);
}
