namespace Emulotl.Switch;

public sealed class CaptureEffect : RendererEffect
{
	private readonly SharedRing _ring;

	protected override bool UsesMemory => true;
	private uint Capacity => (uint)ReadInteger( 56 );

	public CaptureEffect( GuestMemory memory ) : base( memory, EffectKind.Capture ) => _ring = new SharedRing( memory );

	protected override bool Attach( ulong address, ulong size ) => _ring.Attach( RendererData.ReadUInt64( Settings, 64 ), Capacity );

	protected override void Apply( MixBuffers buffers )
	{
		int channels = Math.Min( ReadInteger( 48 ), MaximumBuffers );
		if ( !IsEnabled )
		{
			_ring.Reset();
			return;
		}

		uint capacity = Capacity;
		if ( capacity == 0 || channels <= 0 )
			return;

		uint written = _ring.WritePosition();
		uint offset = 0;
		for ( int i = 0; i < channels; i++ )
		{
			float[] source = buffers[Settings[i]];
			_ring.Write( written + offset, capacity, source );
			SampleMath.Truncate( source );
			offset += (uint)source.Length;
		}

		_ring.CountSamples( offset, capacity );
	}
}
