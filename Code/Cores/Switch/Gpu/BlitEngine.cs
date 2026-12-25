namespace Emulotl.Switch;

public readonly record struct BlitSurface( uint Format, bool IsLinear, int BlockHeightBits, int BlockDepthBits, int Layer, int Pitch, int Width, int Height, ulong Address );

public record struct Blit
{
	public BlitSurface Source;
	public BlitSurface Target;
	public long SourceX;
	public long SourceY;
	public long StepX;
	public long StepY;
	public int TargetX;
	public int TargetY;
	public int Width;
	public int Height;
	public bool IsFiltered;
}

public sealed class BlitEngine : GpuEngine
{
	private const int TargetSurface = 0x80;
	private const int SourceSurface = 0x8C;
	private const int SampleMode = 0x223;
	private const int TargetArea = 0x22C;
	private const int Steps = 0x230;
	private const int SourcePosition = 0x234;
	private const int LaunchMethod = 0x237;

	private readonly GpuChannel _channel;

	public BlitEngine( GpuChannel channel )
	{
		_channel = channel;
		InitialRegisters.Apply( InitialRegisters.Blit, Registers );
	}

	public override void Write( int method, uint value )
	{
		Registers[method] = value;
		if ( method != LaunchMethod )
			return;

		Blit blit = new()
		{
			Source = GetSurface( SourceSurface ),
			Target = GetSurface( TargetSurface ),
			SourceX = GetFixed( SourcePosition ),
			SourceY = GetFixed( SourcePosition + 2 ),
			StepX = GetFixed( Steps ),
			StepY = GetFixed( Steps + 2 ),
			TargetX = (int)Registers[TargetArea],
			TargetY = (int)Registers[TargetArea + 1],
			Width = (int)Registers[TargetArea + 2],
			Height = (int)Registers[TargetArea + 3],
			IsFiltered = (Registers[SampleMode] >> 4 & 1) != 0,
		};
		if ( (Registers[SampleMode] & 1) != 0 )
		{
			blit.SourceX -= blit.StepX >> 33 << 32;
			blit.SourceY -= blit.StepY >> 33 << 32;
		}

		if ( !_channel.Renderer.TryBlit( _channel, blit ) )
			EmuLog.Write( LogCategory.Video, LogLevel.Stub, $"Blit from format 0x{blit.Source.Format:X2} to 0x{blit.Target.Format:X2} is not supported" );
	}

	private long GetFixed( int method ) => (long)Registers[method + 1] << 32 | Registers[method];

	private BlitSurface GetSurface( int first )
	{
		uint block = Registers[first + 2];
		return new BlitSurface( Registers[first], Registers[first + 1] != 0, (int)(block >> 4 & 15), (int)(block >> 8 & 15), (int)Registers[first + 4],
			(int)Registers[first + 5], (int)Registers[first + 6], (int)Registers[first + 7], Address( first + 8 ) );
	}
}
