namespace Emulotl.Switch;

public sealed class PictureParameters
{
	public int WidthInMacroblocks;
	public int HeightInMacroblocks;
	public bool HasChroma;
	public bool IsCabac;
	public bool IsOrderPresent;
	public bool IsDeltaOrderZero;
	public bool IsDeblockingControlled;
	public bool HasRedundantCount;
	public bool AllowsLargeTransform;
	public bool InfersLargeDirect;
	public bool IsWeighted;
	public bool IsIntraConstrained;
	public int BiWeighting;
	public int OrderType;
	public int OrderBits;
	public int FrameNumberBits;
	public int InitialQuantizer;
	public int FirstChromaOffset;
	public int SecondChromaOffset;
	public int FrameNumber;
	public int Order;
	public readonly int[] ReferenceCounts = new int[2];
	public readonly byte[] SmallScaling = new byte[6 * 16];
	public readonly byte[] LargeScaling = new byte[2 * 64];
	public readonly List<PictureReference> References = new();
}

public readonly record struct PictureReference( VideoPicture Picture, int FrameNumber, int Order, bool IsLongTerm );
