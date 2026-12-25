using System.Buffers.Binary;

namespace Emulotl.Switch;

public abstract class ChannelEffect( GuestMemory memory, EffectKind kind, bool swapsSurround ) : RendererEffect( memory, kind )
{
	protected const int MaximumChannels = 6;
	protected const int Milliseconds = 1000;

	private const float FixedUnit = 1f / (1 << 14);
	private const int MaximumCountOffset = 12;
	private const int CountOffset = 14;

	private readonly float[][] _inputs = new float[MaximumChannels][];
	private readonly float[][] _outputs = new float[MaximumChannels][];

	protected override bool UsesMemory => true;
	protected virtual bool ChecksChannels => true;
	protected int ChannelCount => BinaryPrimitives.ReadUInt16LittleEndian( Settings.AsSpan( CountOffset ) );

	protected override bool Accepts( ReadOnlySpan<byte> settings )
		=> !ChecksChannels || IsChannelCount( BinaryPrimitives.ReadUInt16LittleEndian( settings[MaximumCountOffset..] ) );

	private static bool IsChannelCount( int count ) => count is 1 or 2 or 4 or 6;

	protected override void Apply( MixBuffers buffers )
	{
		int count = Math.Min( ChannelCount, MaximumChannels );
		for ( int i = 0; i < count; i++ )
		{
			int route = swapsSurround && count == MaximumChannels ? SwapSurround( i ) : i;
			_inputs[i] = buffers[Settings[route]];
			_outputs[i] = buffers[Settings[MaximumChannels + route]];
		}

		if ( !IsEnabled || !IsChannelCount( ChannelCount ) )
		{
			for ( int i = 0; i < count; i++ )
				Copy( _inputs[i], _outputs[i] );
			return;
		}

		Change change = TakeChange();
		if ( change == Change.Created )
			Create();
		if ( change != Change.None )
			Configure();
		Render( _inputs, _outputs );
	}

	private static int SwapSurround( int channel ) => channel switch
	{
		2 or 3 => channel + 2,
		4 or 5 => channel - 2,
		_ => channel,
	};

	protected float ReadFixed( int offset ) => ReadInteger( offset ) * FixedUnit;

	protected abstract void Create();

	protected abstract void Configure();

	protected abstract void Render( float[][] inputs, float[][] outputs );
}
