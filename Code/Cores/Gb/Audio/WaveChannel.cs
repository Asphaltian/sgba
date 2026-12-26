namespace Emulotl.Gb;

public sealed class WaveChannel( Gb gb, GbAudio audio )
{
	private const int Index = 2;
	private const int SampleCount = 32;
	private const int StartDelay = 3;
	private const int Muted = 4;

	private int _sample;
	private byte _current;
	private int _shift;
	private int _period;
	private int _countdown;
	private bool _hasJustRead;
	private bool _isPulsed;
	private int _lateRead;

	public LengthCounter Length { get; } = new( 256 );
	public bool IsActive;
	public bool IsDacEnabled;

	public bool NeedsExactRun => _lateRead != 0 || IsDacEnabled && _isPulsed;

	private int Reload => _period ^ 0x7FF;
	private int CurrentRegister => Register.WaveStart + _sample / 2;

	public void Clear()
	{
		_sample = _current = 0;
		_shift = _period = _countdown = _lateRead = 0;
		_hasJustRead = _isPulsed = IsActive = IsDacEnabled = false;
		Length.Clear();
	}

	public void PowerOn() => _shift = Muted;

	public void RunLateRead( int cycles )
	{
		if ( _lateRead == 0 )
			return;

		_lateRead = Math.Max( _lateRead - cycles, 0 );
		if ( _lateRead != 0 )
			return;

		_current = ReadBus();
		if ( IsActive )
			UpdateSample( 0 );
	}

	public void Run( int cycles )
	{
		_hasJustRead = false;
		if ( IsActive )
			Play( cycles );
		else if ( IsDacEnabled && _isPulsed )
			RunInactive( cycles );
	}

	public byte ReadMemory( int register )
	{
		if ( !IsActive )
			return gb.Io[register];
		return gb.IsColor || _hasJustRead ? gb.Io[CurrentRegister] : (byte)0xFF;
	}

	public void WriteMemory( int register, byte value )
	{
		if ( !IsActive )
			gb.Io[register] = value;
		else if ( gb.IsColor || _hasJustRead )
			gb.Io[CurrentRegister] = value;
	}

	public void WriteDac( byte value )
	{
		IsDacEnabled = (value & 0x80) != 0;
		if ( IsDacEnabled )
			return;

		_isPulsed = false;
		if ( IsActive )
		{
			if ( _countdown == 0 )
				_current = gb.Io[Register.WaveStart + (gb.Cpu.ProgramCounter & 0xF)];
			else if ( _hasJustRead && !gb.IsColor )
				_current = gb.Io[Register.WaveStart + (Register.NR30 & 0xF)];
		}

		Stop();
	}

	public void WriteVolume( byte value )
	{
		int volume = value >> 5 & 3;
		_shift = volume == 0 ? Muted : volume - 1;
		if ( IsActive )
			UpdateSample( 0 );
	}

	public void WritePeriodLow( byte value )
	{
		_period = _period & 0x700 | value;
		if ( _lateRead == 1 )
			_countdown = Reload;
	}

	public void WritePeriodHigh( byte value )
	{
		_period = _period & 0xFF | (value & 7) << 8;
		if ( (value & 0x80) != 0 )
			Trigger();
	}

	public void Stop()
	{
		IsActive = false;
		audio.UpdateSample( Index, 0, 0 );
	}

	public void DoSavestate( Savestate file )
	{
		file.Var( ref _sample );
		file.Var( ref _current );
		file.Var( ref _shift );
		file.Var( ref _period );
		file.Var( ref _countdown );
		file.Var( ref _hasJustRead );
		file.Var( ref _isPulsed );
		file.Var( ref _lateRead );
		file.Var( ref IsActive );
		file.Var( ref IsDacEnabled );
		Length.DoSavestate( file );
	}

	private void Play( int cycles )
	{
		int left = cycles;
		while ( left > _countdown )
		{
			left -= _countdown + 1;
			_countdown = Reload;
			_sample = _sample + 1 & SampleCount - 1;
			_current = gb.Io[CurrentRegister];
			UpdateSample( cycles - left );
			_hasJustRead = true;
		}

		if ( left == 0 )
			return;

		_countdown -= left;
		_hasJustRead = false;
	}

	private void RunInactive( int cycles )
	{
		int left = cycles;
		while ( left > _countdown )
		{
			left -= _countdown + 1;
			_countdown = Reload;
			if ( left != 0 )
				_current = ReadBus();
			else
				_lateRead = 1;
		}

		_countdown -= left;
		if ( _countdown == 0 )
			_lateRead = 2;
	}

	private byte ReadBus()
	{
		bool isReleased = !gb.IsColor && !IsActive && IsDacEnabled && _isPulsed;
		return isReleased ? (byte)0xFF : gb.Io[Register.WaveStart + (gb.Cpu.LastAddress & 0xF)];
	}

	private void Trigger()
	{
		_isPulsed = true;
		if ( IsActive && _countdown == 0 )
		{
			if ( !gb.IsColor )
				CorruptMemory();
			_current = gb.Io[Register.WaveStart];
		}

		_sample = 0;
		if ( IsDacEnabled )
		{
			IsActive = true;
			UpdateSample( 0 );
		}

		_countdown = Reload + StartDelay;
		Length.Restart();
	}

	private void CorruptMemory()
	{
		Span<byte> memory = gb.Io.AsSpan( Register.WaveStart, SampleCount / 2 );
		int offset = _sample + 1 >> 1 & 0xF;
		if ( offset < 4 )
		{
			memory[0] = memory[offset];
			return;
		}

		int first = offset & ~3;
		memory[first] = (byte)(memory[0] & memory[first] | memory[0] & memory[offset] | memory[first] & memory[offset]);
		memory.Slice( first, 4 ).CopyTo( memory );
	}

	private void UpdateSample( int offset )
	{
		int level = (_sample & 1) != 0 ? _current & 0xF : _current >> 4;
		audio.UpdateSample( Index, (byte)(level >> _shift), offset );
	}
}
