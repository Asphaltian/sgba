using System.IO;

namespace Emulotl.Switch;

public sealed class Vp9Unit( GpuMemory memory, NvdecRegisters registers )
{
	private const int CurrentSurface = Vp9Parameters.ReferenceCount;
	private const int BlockHeightBits = 1;

	private readonly VideoMemory _surfaces = new( memory );
	private readonly Vp9Parameters _parameters = new();
	private readonly Vp9Decoder _decoder = new();
	private readonly Dictionary<ulong, Vp9Picture> _pictures = new();
	private readonly List<Vp9Picture> _spares = [];
	private byte[] _stream = [];
	private byte[] _counts = [];

	public void Decode()
	{
		registers.Read( NvdecRegisters.Setup, _parameters.Data );
		int width = _parameters.GetWidth( CurrentSurface );
		int height = _parameters.GetHeight( CurrentSurface );
		if ( width == 0 || height == 0 )
			return;

		Vp9Frame frame = _decoder.Frame;
		for ( int i = 0; i < CurrentSurface; i++ )
			frame.References[i].Set( _parameters.IsIntra ? null : GetReference( i ), width, height );
		if ( (_parameters.Flags & Vp9FrameFlags.Key) != 0 )
			ReleasePictures();

		Vp9Picture target = TakePicture( width, height );
		frame.Begin( _parameters, target );
		registers.Read( NvdecRegisters.Vp9Probabilities, frame.Probabilities );
		if ( _parameters.UsesPreviousVectors )
			registers.Read( NvdecRegisters.Vp9OldVectors, frame.PreviousVectors );

		registers.Read( NvdecRegisters.Stream, VideoMemory.Reserve( ref _stream, _parameters.StreamSize ) );
		try
		{
			_decoder.Decode( _stream, _parameters.StreamSize );
		}
		catch ( InvalidDataException exception )
		{
			EmuLog.Write( LogCategory.Hardware, LogLevel.Warn, $"Video frame damaged: {exception.Message}" );
		}

		ulong source = registers.GetSource( NvdecRegisters.Luma + CurrentSurface );
		if ( _pictures.Remove( source, out Vp9Picture replaced ) )
			_spares.Add( replaced );
		_pictures[source] = target;
		WriteResults( target );
	}

	private void ReleasePictures()
	{
		_spares.Clear();
		_spares.AddRange( _pictures.Values );
		_pictures.Clear();
	}

	private Vp9Picture TakePicture( int width, int height )
	{
		int index = _spares.FindIndex( spare => spare.Width == width && spare.Height == height );
		if ( index < 0 )
			return new Vp9Picture( width, height );

		Vp9Picture picture = _spares[index];
		_spares.RemoveAt( index );
		return picture;
	}

	private Vp9Picture GetReference( int surface )
	{
		int width = _parameters.GetWidth( surface );
		int height = _parameters.GetHeight( surface );
		ulong source = registers.GetSource( NvdecRegisters.Luma + surface );
		if ( _pictures.TryGetValue( source, out Vp9Picture picture ) && picture.Width == width && picture.Height == height )
			return picture;
		if ( width == 0 || height == 0 )
			return null;

		picture = TakePicture( width, height );
		_surfaces.Read( registers[NvdecRegisters.Luma + surface], GetLumaLayout( picture ), picture.Planes[0] );
		_surfaces.ReadPairs( registers[NvdecRegisters.Chroma + surface], GetChromaLayout( picture ), picture.Planes[1], picture.Planes[2] );
		return _pictures[source] = picture;
	}

	private void WriteResults( Vp9Picture picture )
	{
		Vp9Frame frame = _decoder.Frame;
		registers.Write( NvdecRegisters.Vp9NewVectors, frame.Vectors );
		Span<byte> counts = VideoMemory.Reserve( ref _counts, frame.Counts.Length * sizeof( uint ) );
		Buffer.BlockCopy( frame.Counts, 0, _counts, 0, counts.Length );
		registers.Write( NvdecRegisters.Vp9Counts, counts );

		_surfaces.Write( registers[NvdecRegisters.Luma + CurrentSurface], GetLumaLayout( picture ), picture.Planes[0] );
		_surfaces.WritePairs( registers[NvdecRegisters.Chroma + CurrentSurface], GetChromaLayout( picture ), picture.Planes[1], picture.Planes[2] );
	}

	private static BlockLayout GetLumaLayout( Vp9Picture picture ) => new( picture.Width, picture.Height, BlockHeightBits, 0 );

	private static BlockLayout GetChromaLayout( Vp9Picture picture ) => new( picture.Planes[1].Width * 2, picture.Planes[1].Height, BlockHeightBits, 0 );
}
