namespace Emulotl.Switch;

public readonly record struct PictureArea( int Left, int Top, int Right, int Bottom, int Transform )
{
	private const int FlipHorizontal = 1;
	private const int FlipVertical = 2;

	public bool IsCropped => Right > Left && Bottom > Top;
	public bool IsMirrored => (Transform & FlipHorizontal) != 0;
	public bool IsUpsideDown => (Transform & FlipVertical) != 0;
}
