using System.Buffers;

namespace Emulotl.Switch;

public abstract class HostImage
{
	public Texture Host { get; private set; }
	public int Index { get; private set; }
	public ImageFormat Format { get; init; }
	public int Width { get; init; }
	public int Height { get; init; }
	public SurfaceFormat Kind { get; init; }

	protected void SetHost( Texture host )
	{
		Host = host;
		Index = host.Index;
	}

	public void Release()
	{
		Host?.Dispose();
		Host = null;
	}
}

public sealed class TextureImage : HostImage
{
	public TextureShape Shape { get; init; }
	public int Depth { get; init; }
	public int Levels { get; init; }
	public bool IsTarget { get; init; }

	public void CreateHost( byte[] data, int size )
	{
		Texture host;
		switch ( Shape )
		{
			case TextureShape.LineArray or TextureShape.PlaneArray:
				TextureArrayBuilder array = Texture.CreateArray( Width, Height, Depth, Format ).WithMips( Levels );
				if ( IsTarget )
					array = array.WithUAVBinding();
				host = (data is null ? array : array.WithData( data, size )).Finish();
				break;
			case TextureShape.Volume or TextureShape.VolumeArray:
				Texture3DBuilder volume = Texture.CreateVolume( Width, Height, Depth, Format ).WithMips( Levels );
				if ( IsTarget )
					volume = volume.WithUAVBinding();
				host = (data is null ? volume : volume.WithData( data, size )).Finish();
				break;
			case TextureShape.Cube or TextureShape.CubeArray:
				TextureCubeBuilder cube = Texture.CreateCube( Width, Height, Format ).WithMips( Levels );
				if ( IsTarget )
					cube = cube.WithUAVBinding();
				host = (data is null ? cube : cube.WithData( data, size )).Finish();
				break;
			default:
				Texture2DBuilder plane = Texture.Create( Width, Height, Format ).WithMips( Levels );
				if ( IsTarget )
					plane = plane.WithUAVBinding();
				host = (data is null ? plane : plane.WithData( data, size )).Finish();
				break;
		}

		if ( data is not null )
			ArrayPool<byte>.Shared.Return( data );
		SetHost( host );
	}
}

public sealed class SamplerImage( SamplerDescriptor descriptor )
{
	public SamplerDescriptor Descriptor => descriptor;
	public int Index { get; set; } = -1;
}

public sealed class RenderSurface : HostImage
{
	private const int RepeatsToTrust = 30;
	private const int LongestGap = 8;

	private long _playedPlan;
	private int _repeats;

	public GpuMemory Memory { get; init; }
	public ulong Address { get; init; }
	public ulong GuestAddress { get; init; }
	public ulong Size { get; init; }
	public SampleGrid Samples { get; init; } = SampleGrid.Single;
	public bool IsSnapshot { get; init; }
	public RenderSurface Snapshot { get; set; }
	public long SnapshotDraw { get; set; }
	public int Version { get; set; }
	public int EdgeVersion { get; set; } = -1;
	public ulong EdgeHash { get; set; }
	public int Changes { get; set; }
	public bool HasContent { get; set; }
	public bool IsWritten { get; set; }
	public long LastDraw { get; set; }
	public long LastPlan { get; set; }
	public int PixelWidth => Math.Max( Width / Samples.X, 1 );
	public int PixelHeight => Math.Max( Height / Samples.Y, 1 );
	public bool IsRedrawn => _repeats >= RepeatsToTrust;

	public void CreateHost()
		=> SetHost( Texture.CreateRenderTarget()
			.WithSize( PixelWidth, PixelHeight )
			.WithFormat( Format )
			.WithMSAA( SampleGrid.GetAmount( Samples.HostCount ) )
			.WithUAVBinding( IsSnapshot && !Kind.IsDepth )
			.Create() );

	public void Play( long plan )
	{
		if ( plan == _playedPlan )
			return;

		_repeats = plan - _playedPlan <= LongestGap ? _repeats + 1 : 0;
		_playedPlan = plan;
	}
}
