using System.Buffers.Binary;

namespace Emulotl.Switch;

public sealed class SwitchInput
{
	private const int SharedSize = 0x40000;
	private const int EntryCount = 17;
	private const int HeaderSize = 32;
	private const int DebugPadOffset = 0;
	private const int TouchOffset = 0x400;
	private const int MouseOffset = 0x3400;
	private const int KeyboardOffset = 0x3800;
	private const int DebugMouseOffset = 0x3DC00;
	private const int PadOffset = 0x9A00;
	private const int PadSize = 0x5000;
	private const int PadCount = 10;
	private const int HandheldPad = 8;
	private const int ProStates = 40;
	private const int HandheldStates = 888;
	private const int PairStates = 1736;
	private const int SystemStates = 5128;
	private const int StateSize = 40;
	private const int MotionStates = 5976;
	private const int MotionStride = 1800;
	private const int MotionCount = 6;
	private const int RightPairMotion = 3;
	private const int MotionSize = 96;
	private const int TouchSize = 656;
	private const int DebugPadSize = 32;
	private const int MouseSize = 40;
	private const int KeyboardSize = 48;
	private const int FirstTouch = 16;
	private const int StickRange = 0x7FFF;
	private const float StickThreshold = 0.5f;
	private const uint ProController = 1;
	private const uint Handheld = 2;
	private const uint JoyConPair = 4;
	private const uint ProDevice = 1;
	private const uint HandheldDevices = 0xC;
	private const uint PairDevices = 0x30;
	private const uint ProFooter = 12;
	private const uint PairFooter = 5;
	private const uint HandheldFooter = 4;
	private const uint IsConnected = 1;
	private const uint IsWired = 2;
	private const uint ArePairSidesConnected = 0x14;
	private const uint TouchDiameter = 10;
	private const float MainShare = 0.85f;
	private const float OtherShare = 0.15f;

	[SkipHotload]
	private static int[] _stateLists = [ProStates, HandheldStates, PairStates, 2584, 3432, 4280];

	private readonly Kernel _kernel;
	private uint _supportedStyles = 0x1F;
	private int _pad;
	private bool _isPadActive;
	private bool _isTouchActive;
	private readonly VibrationValue[] _vibrations = [VibrationValue.Still, VibrationValue.Still];

	public SharedMemory Shared { get; }
	public KernelEvent StyleChanged { get; }

	public ulong Buttons { get; set; }
	public MotionSensor Motion { get; } = new();
	public StickState Left { get; set; }
	public StickState Right { get; set; }
	public bool IsTouched { get; set; }
	public bool IsHandheld { get; set; }
	public int TouchX { get; set; }
	public int TouchY { get; set; }
	public bool IsVibrationPermitted { get; set; } = true;
	public Vector2 Rumble => IsVibrationPermitted ? new( MixLow( _vibrations[1] ), MixHigh( _vibrations[0] ) ) : default;

	public uint SupportedStyles
	{
		get => _supportedStyles;
		set
		{
			_supportedStyles = value;
			Connect();
		}
	}

	public SwitchInput( Kernel kernel )
	{
		_kernel = kernel;
		Shared = new SharedMemory( kernel.Space, SharedSize );
		StyleChanged = new KernelEvent( kernel );
		foreach ( int offset in _stateLists )
			PreparePads( offset );
		PreparePads( SystemStates );
		for ( int i = 0; i < MotionCount; i++ )
			PreparePads( MotionStates + i * MotionStride );
		foreach ( int offset in (ReadOnlySpan<int>)[DebugPadOffset, TouchOffset, MouseOffset, KeyboardOffset, 0x4C00, 0x4E00, 0x5000, 0x3BA00] )
			WriteLong( Memory[offset..], 8, EntryCount );
	}

	private Span<byte> Memory => _kernel.Memory.GetPages( Shared.Offset, SharedSize );

	private Span<byte> Pad => GetPad( _pad );

	private Span<byte> GetPad( int index ) => Memory.Slice( PadOffset + index * PadSize, PadSize );

	public VibrationValue GetVibration( uint device ) => _vibrations[GetSide( device )];

	public void Vibrate( uint device, VibrationValue value ) => _vibrations[GetSide( device )] = value;

	private static uint GetSide( uint device ) => device >> 16 & 1;

	private static float MixLow( VibrationValue value ) => Math.Min( value.LowAmplitude * MainShare + value.HighAmplitude * OtherShare, 1f );

	private static float MixHigh( VibrationValue value ) => Math.Min( value.LowAmplitude * OtherShare + value.HighAmplitude * MainShare, 1f );

	private void PreparePads( int offset )
	{
		for ( int i = 0; i < PadCount; i++ )
			WriteLong( Memory[(PadOffset + i * PadSize + offset)..], 8, EntryCount );
	}

	public void ActivatePads()
	{
		_isPadActive = true;
		Connect();
	}

	public void ActivateTouch()
	{
		_isTouchActive = true;
		Fill( TouchOffset, TouchSize );
	}

	public void ActivateDebugPad() => Fill( DebugPadOffset, DebugPadSize );

	public void ActivateMouse() => Fill( MouseOffset, MouseSize );

	public void ActivateDebugMouse() => Fill( DebugMouseOffset, MouseSize );

	public void ActivateKeyboard() => Fill( KeyboardOffset, KeyboardSize );

	private void Fill( int offset, int size )
	{
		for ( int i = 0; i < EntryCount; i++ )
			AppendEmpty( Memory[offset..], size );
	}

	private void Connect()
	{
		uint style = _isPadActive ? GetStyle() : 0;
		if ( BinaryPrimitives.ReadUInt32LittleEndian( Pad ) == style )
			return;

		Write( Pad, 0, 0 );
		_pad = style == Handheld ? HandheldPad : 0;
		Span<byte> pad = Pad;
		Write( pad, 0, style );
		Write( pad, 4, 0 );
		Write( pad, 8, 0 );
		Write( pad, 12, 0xFF828282 );
		Write( pad, 16, 0xFF0F0F0F );
		Write( pad, 20, 0 );
		Write( pad, 24, 0xFFE6B90A );
		Write( pad, 28, 0xFF1E1E00 );
		Write( pad, 32, 0xFF283CFF );
		Write( pad, 36, 0xFF0A0A1E );
		Write( pad, 16776, style switch { JoyConPair => PairDevices, Handheld => HandheldDevices, _ => ProDevice } );
		WriteLong( pad, 16784, 7 << 3 | 1 << 11 | 1 << 13 | 1 << 14 );
		Write( pad, 16796, 4 );
		Write( pad, 16800, 4 );
		Write( pad, 16804, 4 );
		Write( pad, 16812, style switch { JoyConPair => PairFooter, Handheld => HandheldFooter, _ => ProFooter } );
		StyleChanged.Signal();
	}

	private uint GetStyle()
	{
		if ( (_supportedStyles & ProController) != 0 )
			return ProController;

		return (_supportedStyles & JoyConPair) == 0 && IsHandheld ? _supportedStyles & Handheld : _supportedStyles & JoyConPair;
	}

	public void Update()
	{
		for ( int i = 0; i < PadCount; i++ )
			UpdatePad( GetPad( i ) );
		AppendEmpty( Memory[DebugPadOffset..], DebugPadSize );
		AppendEmpty( Memory[MouseOffset..], MouseSize );
		UpdateTouch();
	}

	private void UpdatePad( Span<byte> pad )
	{
		uint style = BinaryPrimitives.ReadUInt32LittleEndian( pad );
		int active = style switch { ProController => ProStates, Handheld => HandheldStates, JoyConPair => PairStates, _ => 0 };
		foreach ( int states in _stateLists )
		{
			if ( states != active )
				AppendEmpty( pad[states..], StateSize );
		}

		if ( active != 0 )
			UpdateState( pad, active );
		UpdateMotion( pad, style );
	}

	private void UpdateState( Span<byte> pad, int states )
	{
		Span<byte> state = stackalloc byte[StateSize];
		state.Clear();
		WriteLong( state, 8, Buttons | Directions( Left, 16 ) | Directions( Right, 20 ) );
		Write( state, 16, (uint)(int)(Left.X * StickRange) );
		Write( state, 20, (uint)(int)(Left.Y * StickRange) );
		Write( state, 24, (uint)(int)(Right.X * StickRange) );
		Write( state, 28, (uint)(int)(Right.Y * StickRange) );
		Write( state, 32, IsConnected | (states == PairStates ? ArePairSidesConnected : IsWired) );
		Append( pad[states..], state );
		Append( pad[SystemStates..], state );
	}

	private void UpdateMotion( Span<byte> pad, uint style )
	{
		Span<byte> state = stackalloc byte[MotionSize];
		for ( int i = 0; i < MotionCount; i++ )
		{
			state.Clear();
			bool isActive = style switch { ProController => i == 0, Handheld => i == 1, JoyConPair => i is 2 or RightPairMotion, _ => false };
			if ( isActive )
				WriteMotion( state );
			if ( isActive || style == 0 || i == RightPairMotion )
				Write( state, 88, IsConnected );
			Append( pad[(MotionStates + i * MotionStride)..], state );
		}
	}

	private void WriteMotion( Span<byte> state )
	{
		Write( state, 16, Motion.Acceleration );
		Write( state, 28, Motion.AngularVelocity );
		Write( state, 40, Motion.Angle );
		(Vector3 x, Vector3 y, Vector3 z) = Motion.GetDirection();
		Write( state, 52, x );
		Write( state, 64, y );
		Write( state, 76, z );
	}

	private void UpdateTouch()
	{
		Span<byte> state = stackalloc byte[TouchSize];
		state.Clear();
		Span<byte> list = Memory[TouchOffset..];
		if ( _isTouchActive && IsTouched )
		{
			Write( state, 8, 1 );
			Span<byte> touch = state[FirstTouch..];
			WriteLong( touch, 0, GetNextSample( list, TouchSize ) );
			Write( touch, 16, (uint)TouchX );
			Write( touch, 20, (uint)TouchY );
			Write( touch, 24, TouchDiameter );
			Write( touch, 28, TouchDiameter );
		}

		Append( list, state );
	}

	private static ulong Directions( StickState stick, int shift )
	{
		ulong mask = 0;
		if ( stick.X < -StickThreshold )
			mask |= 1;
		if ( stick.Y > StickThreshold )
			mask |= 2;
		if ( stick.X > StickThreshold )
			mask |= 4;
		if ( stick.Y < -StickThreshold )
			mask |= 8;
		return mask << shift;
	}

	private static void AppendEmpty( Span<byte> list, int size )
	{
		Span<byte> state = stackalloc byte[size];
		state.Clear();
		Append( list, state );
	}

	private static void Append( Span<byte> list, Span<byte> state )
	{
		ulong count = BinaryPrimitives.ReadUInt64LittleEndian( list[24..] );
		ulong next = count == 0 ? 0 : (BinaryPrimitives.ReadUInt64LittleEndian( list[16..] ) + 1) % EntryCount;
		int stride = state.Length + 8;
		ulong sample = GetNextSample( list, state.Length );
		WriteLong( state, state.Length == MotionSize ? 8 : 0, sample );
		Span<byte> entry = list.Slice( HeaderSize + (int)next * stride, stride );
		WriteLong( entry, 0, sample * 2 );
		state.CopyTo( entry[8..] );
		WriteLong( list, 16, next );
		WriteLong( list, 24, Math.Min( count + 1, EntryCount - 1 ) );
	}

	private static ulong GetNextSample( Span<byte> list, int size )
	{
		if ( BinaryPrimitives.ReadUInt64LittleEndian( list[24..] ) == 0 )
			return 1;

		int tail = (int)BinaryPrimitives.ReadUInt64LittleEndian( list[16..] );
		return BinaryPrimitives.ReadUInt64LittleEndian( list[(HeaderSize + tail * (size + 8))..] ) / 2 + 1;
	}

	private static void Write( Span<byte> target, int offset, uint value ) => BinaryPrimitives.WriteUInt32LittleEndian( target[offset..], value );

	private static void Write( Span<byte> target, int offset, Vector3 value )
	{
		BinaryPrimitives.WriteSingleLittleEndian( target[offset..], value.x );
		BinaryPrimitives.WriteSingleLittleEndian( target[(offset + 4)..], value.y );
		BinaryPrimitives.WriteSingleLittleEndian( target[(offset + 8)..], value.z );
	}

	private static void WriteLong( Span<byte> target, int offset, ulong value ) => BinaryPrimitives.WriteUInt64LittleEndian( target[offset..], value );
}
