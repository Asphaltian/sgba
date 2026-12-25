namespace Emulotl.Switch;

public sealed class RendererMix
{
	public const int DataSize = 2352;
	public const int FinalId = 0;
	public const int NoMix = int.MaxValue;

	private const int NoEffect = -1;
	private const int VolumeStart = 36;

	public readonly float[] Volumes = new float[VoiceChannel.MixCount * VoiceChannel.MixCount];
	private readonly int[] _effects;

	public float Volume { get; private set; }
	public int BufferCount { get; private set; }
	public bool IsUsed { get; private set; }
	public int Target { get; private set; } = NoMix;
	public int Splitter { get; private set; } = RendererVoice.NoSplitter;
	public int FirstBuffer { get; set; }

	public RendererMix( int effectCount )
	{
		_effects = new int[effectCount];
		Array.Fill( _effects, NoEffect );
	}

	public static bool IsUsedIn( ReadOnlySpan<byte> data ) => data[12] != 0;

	public static int CountBuffers( ReadOnlySpan<byte> data ) => RendererData.ReadInt32( data, 8 );

	public static int FindId( ReadOnlySpan<byte> data ) => RendererData.ReadInt32( data, 16 );

	public void Update( ReadOnlySpan<byte> data, bool hasSplitters, RendererEffect[] effects )
	{
		IsUsed = IsUsedIn( data );
		if ( !IsUsed )
			return;

		int id = FindId( data );
		Volume = RendererData.ReadSingle( data, 0 );
		BufferCount = CountBuffers( data );
		Target = RendererData.ReadInt32( data, 2340 );
		Splitter = hasSplitters ? RendererData.ReadInt32( data, 2344 ) : RendererVoice.NoSplitter;
		RendererData.ReadSingles( data[VolumeStart..], Volumes );
		Array.Fill( _effects, NoEffect );
		for ( int i = 0; i < effects.Length; i++ )
		{
			if ( effects[i].MixId == id && (uint)effects[i].Order < (uint)_effects.Length )
				_effects[effects[i].Order] = i;
		}
	}

	public void ApplyEffects( RendererEffect[] effects, float[][] buffers )
	{
		foreach ( int effect in _effects )
		{
			if ( effect == NoEffect )
				return;
			effects[effect].Process( new MixBuffers( buffers, FirstBuffer ) );
		}
	}
}
