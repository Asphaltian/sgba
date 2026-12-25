namespace Emulotl.Switch;

public sealed class SharedEffect : RendererEffect
{
	private readonly SharedRing _send;
	private readonly SharedRing _return;

	protected override bool UsesMemory => true;
	private uint Capacity => (uint)ReadInteger( 56 );

	public SharedEffect( GuestMemory memory ) : base( memory, EffectKind.Shared ) => (_send, _return) = (new SharedRing( memory ), new SharedRing( memory ));

	protected override bool Attach( ulong address, ulong size )
		=> _send.Attach( RendererData.ReadUInt64( Settings, 64 ), Capacity ) && _return.Attach( RendererData.ReadUInt64( Settings, 80 ), Capacity );

	protected override void Apply( MixBuffers buffers )
	{
		int channels = Math.Min( ReadInteger( 48 ), MaximumBuffers );
		if ( !IsEnabled )
		{
			_send.Reset();
			_return.Reset();
			for ( int i = 0; i < channels; i++ )
				Copy( buffers[Settings[i]], buffers[Settings[MaximumBuffers + i]] );
			return;
		}

		uint capacity = Capacity;
		if ( capacity == 0 || channels <= 0 )
			return;

		uint written = _send.WritePosition();
		uint read = _return.ReadPosition();
		uint offset = 0;
		for ( int i = 0; i < channels; i++ )
		{
			float[] source = buffers[Settings[i]];
			float[] target = buffers[Settings[MaximumBuffers + i]];
			_send.Write( written + offset, capacity, source );
			SampleMath.Truncate( source );
			_return.Read( read + offset, capacity, target );
			offset += (uint)source.Length;
		}

		_send.MoveWrite( offset, capacity );
		_return.MoveRead( offset, capacity );
	}
}
