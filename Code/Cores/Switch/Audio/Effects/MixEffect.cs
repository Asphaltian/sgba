namespace Emulotl.Switch;

public sealed class MixEffect( GuestMemory memory ) : RendererEffect( memory, EffectKind.Mix )
{
	private const int OutputStart = MaximumBuffers;
	private const int VolumeStart = MaximumBuffers * 2;
	private const int CountOffset = VolumeStart + MaximumBuffers * sizeof( float );

	protected override void Apply( MixBuffers buffers )
	{
		if ( !IsEnabled )
			return;

		int count = Math.Min( ReadInteger( CountOffset ), MaximumBuffers );
		for ( int i = 0; i < count; i++ )
		{
			float volume = ReadFloat( VolumeStart + i * sizeof( float ) );
			if ( volume != 0f )
				SampleMath.Add( buffers[Settings[i]], buffers[Settings[OutputStart + i]], volume );
		}
	}
}
