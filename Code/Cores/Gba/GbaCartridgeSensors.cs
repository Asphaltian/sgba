using System.IO;

namespace Emulotl.Gba;

[Flags]
public enum GbaCartridgeDevices
{
	None = 0,
	Rtc = 1,
	Rumble = 2,
	LightSensor = 4,
	Gyro = 8,
	Tilt = 16,
	EReader = 128,
	NoOverride = 0x8000,

	Gpio = Rtc | Rumble | LightSensor | Gyro | Tilt,
}

public partial class GbaCartridgeHardware
{
	private const int DefaultTilt = 0xFFF;
	private const int DarkLightLevel = 0xFF;

	private bool _hasMotion;
	private MotionState _motion;
	private ushort _gyroSample;
	private bool _gyroEdge;
	private int _tiltX = DefaultTilt;
	private int _tiltY = DefaultTilt;
	private int _tiltState;
	private int _lightCounter;
	private bool _lightEdge;

	private bool _rumbleOn;
	private long _rumbleChanged;
	private long _rumbleOnCycles;

	public float Rumble { get; private set; }

	public void SetMotion( MotionState motion )
	{
		_motion = motion;
		_hasMotion = true;
	}

	private void ResetSensors()
	{
		_gyroSample = 0;
		_gyroEdge = false;
		_tiltX = _tiltY = DefaultTilt;
		_tiltState = 0;
		_lightCounter = 0;
		_lightEdge = false;
		_rumbleOn = false;
		_rumbleChanged = 0;
		_rumbleOnCycles = 0;
		Rumble = 0;
	}

	private void GyroReadPins()
	{
		if ( !_hasMotion )
			return;

		bool output = _gyroEdge && (_pinState & 2) == 0;
		if ( (_pinState & 1) != 0 )
		{
			_gyroSample = (ushort)((_motion.GyroZ >> 21) + 0x700);
			output = true;
		}

		if ( output )
		{
			int bit = _gyroSample >> 15;
			_gyroSample <<= 1;
			OutputPins( bit << 2 );
		}

		_gyroEdge = (_pinState & 2) != 0;
	}

	private void RumbleReadPins()
	{
		long now = Gba.Timing.Now;
		if ( _rumbleOn )
			_rumbleOnCycles += now - _rumbleChanged;

		_rumbleChanged = now;
		_rumbleOn = (_pinState & 8) != 0;
	}

	public void FinishRumbleFrame()
	{
		if ( (Devices & GbaCartridgeDevices.Rumble) == 0 )
			return;

		RumbleReadPins();
		Rumble = Math.Min( _rumbleOnCycles / (float)GbaConstants.VideoTotalLength, 1f );
		_rumbleOnCycles = 0;
	}

	private void LightReadPins()
	{
		if ( (_pinState & 4) != 0 )
			return;

		if ( (_pinState & 2) != 0 )
		{
			_lightCounter = 0;
			_lightEdge = true;
		}

		if ( (_pinState & 1) != 0 && _lightEdge )
			_lightCounter++;

		_lightEdge = (_pinState & 1) == 0;
		OutputPins( (_lightCounter >= DarkLightLevel ? 8 : 0) | (_pinState & 7) );
	}

	public void TiltWrite( uint address, byte value )
	{
		switch ( address )
		{
			case 0x8000 when value == 0x55:
				_tiltState = 1;
				break;

			case 0x8100 when value == 0xAA && _tiltState == 1:
				_tiltState = 0;
				if ( !_hasMotion )
					break;

				_tiltX = 0x3A0 - (_motion.TiltX >> 22);
				_tiltY = 0x3A0 - (_motion.TiltY >> 22);
				break;

			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.GameError, "Invalid tilt sensor write to {0:X4}", address );
				break;
		}
	}

	public byte TiltRead( uint address )
	{
		switch ( address )
		{
			case 0x8200:
				return (byte)_tiltX;
			case 0x8300:
				return (byte)(((_tiltX >> 8) & 0xF) | 0x80);
			case 0x8400:
				return (byte)_tiltY;
			case 0x8500:
				return (byte)((_tiltY >> 8) & 0xF);
			default:
				EmuLog.Write( LogCategory.Hardware, LogLevel.GameError, "Invalid tilt sensor read from {0:X4}", address );
				return 0xFF;
		}
	}

	public void SerializeSensors( BinaryWriter w )
	{
		w.Write( _gyroSample );
		w.Write( _gyroEdge );
		w.Write( _tiltX );
		w.Write( _tiltY );
		w.Write( _tiltState );
		w.Write( _lightCounter );
		w.Write( _lightEdge );
	}

	public void DeserializeSensors( BinaryReader r )
	{
		_gyroSample = r.ReadUInt16();
		_gyroEdge = r.ReadBoolean();
		_tiltX = r.ReadInt32();
		_tiltY = r.ReadInt32();
		_tiltState = r.ReadInt32();
		_lightCounter = r.ReadInt32();
		_lightEdge = r.ReadBoolean();
	}
}
