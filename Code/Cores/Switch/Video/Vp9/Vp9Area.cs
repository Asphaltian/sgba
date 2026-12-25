namespace Emulotl.Switch;

public readonly record struct Vp9Area( byte[] Pixels, int Start, int Stride, int Width, int Height, bool IsSecond );
