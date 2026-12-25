namespace Emulotl.Nds;

public sealed class Mic
{
	private const int InputBufferSize = 2 * 1024;
	private const uint StopCycles = 560190 * 2;

	public MicrophoneInput Input { get; } = new( NdsConstants.MicrophoneSampleRate );

	private readonly short[] _inputBuffer = new short[InputBufferSize];
	private int _inputBufferWritePos;
	private int _inputBufferReadPos;
	private int _inputBufferLevel;

	private bool _open;
	private uint _cycleCount;
	private short _curSample;
	private uint _stopCount;

	public void Reset()
	{
		StopAll();
		ClearInputBuffer();
		_cycleCount = 0;
		_curSample = 0;
		_stopCount = 0;
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "MIC." );
		file.Var( ref _open );
		file.Var( ref _cycleCount );
		file.Var( ref _curSample );
		file.Var( ref _stopCount );

		if ( file.Saving )
			return;

		if ( _open )
		{
			ClearInputBuffer();
			Input.Open();
		}
		else
		{
			Input.Close();
		}
	}

	public void Start()
	{
		_stopCount = 0;
		if ( _open )
			return;

		ClearInputBuffer();
		Input.Open();
		_open = true;
	}

	public void StopAll()
	{
		if ( !_open )
			return;

		_open = false;
		_stopCount = 0;
		Input.Close();
	}

	public void Advance( uint cycles )
	{
		if ( !_open )
		{
			_cycleCount = 0;
			return;
		}

		_cycleCount += cycles;
		while ( _cycleCount >= NdsConstants.MicrophoneCyclesPerSample )
		{
			_cycleCount -= NdsConstants.MicrophoneCyclesPerSample;

			if ( _inputBufferLevel < InputBufferSize >> 2 )
				FeedBuffer();

			if ( _inputBufferLevel == 0 )
				continue;

			_inputBufferLevel--;
			_curSample = _inputBuffer[_inputBufferReadPos];
			_inputBufferReadPos++;
			if ( _inputBufferReadPos >= InputBufferSize )
				_inputBufferReadPos = 0;
		}

		_stopCount += cycles;
		if ( _stopCount >= StopCycles )
			StopAll();
	}

	public short ReadSample() => _open ? _curSample : (short)0;

	private void ClearInputBuffer()
	{
		Array.Clear( _inputBuffer );
		_inputBufferWritePos = 0;
		_inputBufferReadPos = 0;
		_inputBufferLevel = 0;
	}

	private void FeedBuffer()
	{
		int writelen = 3 * (InputBufferSize >> 2);
		while ( writelen > 0 )
		{
			int thislen = Math.Min( writelen, InputBufferSize - _inputBufferWritePos );
			int actuallen = Input.Read( _inputBuffer.AsSpan( _inputBufferWritePos, thislen ) );
			if ( actuallen == 0 )
				break;

			_inputBufferLevel += actuallen;
			_inputBufferWritePos += actuallen;
			if ( _inputBufferWritePos >= InputBufferSize )
				_inputBufferWritePos -= InputBufferSize;

			if ( actuallen < thislen )
				break;
			writelen -= actuallen;
		}
	}
}
