namespace Emulotl.Nds;

public sealed class NdsSaveData : ISaveData
{
	public byte[] Data { get; private set; } = [];
	public int Type { get; private set; }

	private readonly SaveSettler _settler = new();
	private byte[] _loaded = [];

	public void Load( byte[] data ) => _loaded = data ?? [];

	public void Setup( int length, int type )
	{
		if ( length <= 0 )
		{
			Data = [];
			Type = 0;
			return;
		}

		if ( _loaded.Length == length )
		{
			Data = _loaded;
		}
		else
		{
			Data = new byte[length];
			Array.Fill( Data, (byte)0xFF );
			if ( _loaded.Length > 0 )
				Array.Copy( _loaded, Data, Math.Min( _loaded.Length, length ) );
		}

		Type = type;
	}

	public void MarkDirty() => _settler.Mark();

	public bool ConsumeDirty() => _settler.Consume();
}
