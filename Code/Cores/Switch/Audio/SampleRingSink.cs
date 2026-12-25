namespace Emulotl.Switch;

public sealed class SampleRingSink( GuestMemory memory )
{
	private const int MaximumInputs = 6;

	private readonly int[] _inputs = new int[MaximumInputs];
	private ulong _address;
	private int _size;
	private int _inputCount;
	private int _sampleCount;
	private int _at;
	private int _previousAt;
	private bool _isUsed;
	private bool _isUnmapped;

	public int LastWritten { get; private set; }

	public void Reset()
	{
		_isUsed = false;
		_isUnmapped = false;
		_at = 0;
		_previousAt = 0;
		LastWritten = 0;
	}

	public void Update( ReadOnlySpan<byte> settings, bool isUsed )
	{
		if ( isUsed == _isUsed && !_isUnmapped )
			return;

		_isUsed = isUsed;
		_address = RendererData.ReadUInt64( settings, 0 );
		_size = Math.Max( RendererData.ReadInt32( settings, 8 ), 0 );
		_inputCount = Math.Clamp( RendererData.ReadInt32( settings, 12 ), 0, MaximumInputs );
		_sampleCount = Math.Max( RendererData.ReadInt32( settings, 16 ), 0 );
		for ( int i = 0; i < MaximumInputs; i++ )
			_inputs[i] = settings[28 + i];
		_isUnmapped = isUsed && !RendererData.IsMapped( memory, _address, (ulong)_size );
	}

	public void Play( MixBuffers buffers, int sampleCount )
	{
		if ( !_isUsed || _isUnmapped || _size == 0 )
			return;

		Span<byte> data = stackalloc byte[sampleCount * sizeof( short )];
		int at = _at;
		for ( int i = 0; i < _inputCount; i++ )
		{
			float[] source = buffers[_inputs[i]];
			for ( int j = 0; j < sampleCount; j++ )
				BitConverter.TryWriteBytes( data[(j * sizeof( short ))..], (short)Math.Clamp( source[j], short.MinValue, short.MaxValue ) );
			memory.Write( _address + (ulong)at, data[..Math.Min( data.Length, _size - at )] );
			at += data.Length;
			if ( at >= _size )
				at = 0;
		}

		LastWritten = _previousAt;
		_previousAt = _at;
		_at = (_at + _sampleCount * sizeof( short ) * _inputCount) % _size;
	}
}
