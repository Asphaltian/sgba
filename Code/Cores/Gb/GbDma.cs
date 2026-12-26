namespace Emulotl.Gb;

public sealed class GbDma( Gb gb )
{
	private const int Finished = 0xA1;
	private const int WarmUp = 0xFF;
	private const int NoConflict = 0xFFFF;

	private byte _destination = Finished;
	private ushort _source;
	private int _modulo;
	private bool _isRestarting;
	private bool _hasVideoConflict;
	private int _videoConflict;

	private bool _isBlockOnHBlank;
	private int _blocksLeft;
	private ushort _blockSource;
	private ushort _blockDestination;
	private bool _resumesOnWake;

	public bool IsBlockActive;
	public bool IsReading;
	public int PendingCycles;
	public int BlockConflict;

	public bool IsActive => _destination != Finished;
	public bool IsBlockRunning { get; private set; }
	public bool IsCopying => _destination is > 0 and <= 0xA0;
	public bool BlocksOam => IsActive && (_destination != 0 || _isRestarting);
	public bool WaitsForHBlank => _isBlockOnHBlank;
	public ushort Source => _source;
	public byte Last => gb.Video.Oam[_destination - 1];

	public void Reset()
	{
		_destination = Finished;
		_source = 0;
		_modulo = _videoConflict = _blocksLeft = PendingCycles = 0;
		_isRestarting = _hasVideoConflict = _isBlockOnHBlank = _resumesOnWake = false;
		_blockSource = _blockDestination = 0;
		IsBlockActive = IsReading = IsBlockRunning = false;
	}

	public void Start( byte value )
	{
		_isRestarting = _destination is not (Finished or 0xA0);
		PendingCycles = 0;
		_modulo = 2;
		_destination = WarmUp;
		_source = (ushort)(value << 8);
		gb.Io[Register.DMA] = value;
		gb.Video.UpdateStat();
	}

	public bool IsUsing( ushort address )
	{
		if ( !IsActive || address >= 0xFE00 || IsBlockRunning || _destination is WarmUp or 0 || _source == address )
			return false;
		if ( _source >= 0xE000 && (_source & ~0x2000) == address )
			return false;

		GbMemory.Bus bus = gb.Memory.BusOf( address );
		GbMemory.Bus sourceBus = gb.Memory.BusOf( _source );
		if ( gb.IsColor && address >= 0xC000 )
			return sourceBus != GbMemory.Bus.Video;
		return gb.IsColor && _source >= 0xE000 ? bus != GbMemory.Bus.Video : bus == sourceBus;
	}

	public void OverwriteLast( byte value ) => gb.Video.Oam[_destination - 1] = value;

	public void Run( int cycles )
	{
		PendingCycles = cycles;
		Run();
	}

	public void Run()
	{
		if ( !IsActive || gb.Cpu.IsSuspended )
			return;

		int cycles = PendingCycles + _modulo;
		IsReading = true;
		while ( cycles >= 4 )
		{
			cycles -= 4;
			if ( _destination >= 0xA0 )
			{
				_destination++;
				gb.Video.FinishDma();
				break;
			}

			CopyByte();
			_source++;
			_hasVideoConflict = false;
		}

		IsReading = false;
		_modulo = cycles;
		PendingCycles = 0;
	}

	public void RunBlock()
	{
		int cycles = gb.IsDoubleSpeed ? 4 : 2;
		BlockConflict = NoConflict;
		IsBlockRunning = true;
		gb.Advance( cycles );
		while ( IsBlockActive )
		{
			byte value = gb.DataBus;
			BlockConflict = NoConflict;
			if ( _blockSource < 0x8000 || (_blockSource & 0xE000) is 0xC000 or 0xA000 )
				value = gb.Memory.Read( _blockSource );
			if ( IsActive && (_modulo == 2 || gb.IsDoubleSpeed) && (byte)_blockSource < 0xA0 )
				gb.Video.Oam[(byte)_blockSource] = value;
			_blockSource++;
			gb.Advance( cycles );

			int address = _blockDestination & 0x1FFF;
			if ( BlockConflict != NoConflict )
				address &= BlockConflict;
			gb.Video.WriteFromBlock( address, value );
			_blockDestination++;
			if ( (_blockDestination & 0xF) == 0 )
				FinishBlock();
		}

		IsBlockRunning = false;
		if ( !gb.IsDoubleSpeed )
			gb.Advance( 2 );
	}

	public void RememberMode() => _resumesOnWake = (gb.Io[Register.STAT] & 3) != 0;

	public void ResumeBlock()
	{
		if ( _isBlockOnHBlank && (gb.Io[Register.STAT] & 3) == 0 && _resumesOnWake )
			IsBlockActive = true;
	}

	public void StartOnHBlank() => IsBlockActive |= _isBlockOnHBlank;

	public byte ReadBlockState() => (byte)((IsBlockActive || _isBlockOnHBlank ? 0 : 0x80) | _blocksLeft - 1 & 0x7F);

	public void WriteBlockRegister( int register, byte value )
	{
		switch ( register )
		{
			case Register.HDMA1:
				_blockSource = (ushort)(_blockSource & 0xF0 | value << 8);
				if ( _blockSource >= 0xE000 )
					_blockSource |= 0xF000;
				break;
			case Register.HDMA2:
				_blockSource = (ushort)(_blockSource & 0xFF00 | value & 0xF0);
				break;
			case Register.HDMA3:
				_blockDestination = (ushort)(_blockDestination & 0xF0 | value << 8);
				break;
			case Register.HDMA4:
				_blockDestination = (ushort)(_blockDestination & 0xFF00 | value & 0xF0);
				break;
			default:
				StartBlocks( value );
				break;
		}
	}

	public byte ReadObjectDuringCopy( int address )
	{
		if ( IsBlockRunning )
			return gb.Video.ReadOamByte( _blockSource & 0xFE | address & 1 );
		return gb.Video.Oam[_destination != 0xA0 ? _destination & ~1 | address & 1 : address];
	}

	public int ConflictWithVideo( int address )
	{
		if ( !IsCopying || (_source & 0xE000) != 0x8000 )
			return address;

		bool isSuspended = gb.Cpu.IsSuspended;
		int offset = isSuspended ? 0 : 1;
		int source = _source - offset & 0x1FFF;
		if ( !gb.IsColor )
		{
			address |= source;
		}
		else if ( _hasVideoConflict )
		{
			address = _videoConflict & 0x1FFF | address & 0x2000;
		}
		else if ( _modulo != 0 && !isSuspended )
		{
			address = address & 0x2000 | source;
		}
		else
		{
			address &= 0x2000 | source;
			_videoConflict = address;
			_hasVideoConflict = !isSuspended;
		}

		int destination = _destination - offset;
		if ( destination < gb.Video.Oam.Length )
			gb.Video.Oam[destination] = gb.Video.Vram[address & 0x1FFF | gb.Video.Bank << 13];
		return address;
	}

	public void DoSavestate( Savestate file )
	{
		file.Section( "GDMA" );
		file.Var( ref _destination );
		file.Var( ref _source );
		file.Var( ref _modulo );
		file.Var( ref _isRestarting );
		file.Var( ref _hasVideoConflict );
		file.Var( ref _videoConflict );
		file.Var( ref _isBlockOnHBlank );
		file.Var( ref _blocksLeft );
		file.Var( ref _blockSource );
		file.Var( ref _blockDestination );
		file.Var( ref _resumesOnWake );
		file.Var( ref IsBlockActive );
		file.Var( ref PendingCycles );
	}

	private void CopyByte()
	{
		if ( IsBlockRunning && (_blocksLeft > 1 || (_blockDestination & 0xF) != 0xF) )
		{
			_destination++;
			return;
		}

		byte value = 0xFF;
		if ( _source < 0xE000 )
			value = gb.Memory.Read( _source );
		else if ( !gb.IsColor )
			value = gb.Memory.Read( (ushort)(_source & ~0x2000) );
		gb.Video.Oam[_destination++] = value;
	}

	private void StartBlocks( byte value )
	{
		_blocksLeft = (value & 0x7F) + 1;
		bool waitsForHBlank = (value & 0x80) != 0;
		if ( !waitsForHBlank && _isBlockOnHBlank )
		{
			_isBlockOnHBlank = false;
			return;
		}

		_isBlockOnHBlank = waitsForHBlank;
		IsBlockActive = !waitsForHBlank || (gb.Io[Register.STAT] & 3) == 0 && !gb.Video.IsStartingObjectSearch;
	}

	private void FinishBlock()
	{
		if ( --_blocksLeft == 0 || _blockDestination == 0 )
			IsBlockActive = _isBlockOnHBlank = false;
		else if ( _isBlockOnHBlank )
			IsBlockActive = false;
	}
}
