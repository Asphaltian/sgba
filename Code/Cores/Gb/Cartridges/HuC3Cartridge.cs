namespace Emulotl.Gb;

public sealed class HuC3Cartridge( Gb gb, byte[] rom, CartridgeHeader header ) : Cartridge( gb, rom, header )
{
	private const int RamMode = 0xA;
	private const int CommandMode = 0xB;
	private const int ResponseMode = 0xC;
	private const int StatusMode = 0xD;
	private const int InfraredMode = 0xE;
	private const int StatusRequest = 2;

	private readonly MinuteClock _clock = new();
	private int _mode;
	private int _index;
	private int _request;
	private byte _response;
	private bool _isLit;

	public override bool HasInfrared => true;
	public override bool IsSensingInfrared => _mode == InfraredMode;
	public override bool IsInfraredLit => _isLit;

	protected override RealTimeClock Clock => _clock;

	public override void Reset()
	{
		base.Reset();
		_mode = _index = _request = _response = 0;
		_isLit = false;
	}

	public override void WriteRom( ushort address, byte value )
	{
		switch ( address >> 13 )
		{
			case 0:
				_mode = value & 0xF;
				IsRamEnabled = _mode == RamMode;
				break;
			case 1:
				RomBank = value & 0x7F;
				break;
			case 2:
				RamBank = value & 0xF;
				break;
		}
	}

	public override byte ReadRam( ushort address ) => _mode switch
	{
		0 or RamMode => ReadRamBank( address, RamBank ),
		ResponseMode when _request != StatusRequest => _response,
		InfraredMode => (byte)(Gb.Infrared.IsReceiving ? 1 : 0),
		_ => 1
	};

	public override void WriteRam( ushort address, byte value )
	{
		switch ( _mode )
		{
			case CommandMode:
				RunCommand( value >> 4, value & 0xF );
				break;
			case InfraredMode:
				_isLit = (value & 1) != 0;
				break;
			case ResponseMode or StatusMode:
				break;
			default:
				base.WriteRam( address, value );
				break;
		}
	}

	public override void DoSavestate( Savestate file )
	{
		base.DoSavestate( file );
		file.Var( ref _mode );
		file.Var( ref _index );
		file.Var( ref _request );
		file.Var( ref _response );
		file.Var( ref _isLit );
	}

	private void RunCommand( int command, int argument )
	{
		switch ( command )
		{
			case 1:
				if ( _clock.TryRead( _index, out byte digit ) )
					_response = digit;
				_index = _index + 1 & 0xFF;
				break;
			case 2 or 3:
				if ( _clock.Write( _index, argument ) )
					MarkDirty();
				if ( command == 3 )
					_index = _index + 1 & 0xFF;
				break;
			case 4:
				_index = _index & 0xF0 | argument;
				break;
			case 5:
				_index = _index & 0x0F | argument << 4;
				break;
			case 6:
				_request = argument;
				break;
		}
	}
}
