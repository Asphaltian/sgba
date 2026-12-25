namespace Emulotl.Switch;

public enum EffectKind : byte
{
	None,
	Mix,
	Shared,
	Delay,
	Reverb,
	RoomReverb,
	Filter,
	Limiter,
	Capture,
	Compressor,
}

public class RendererEffect
{
	public const int DataSize = 192;
	public const int StatusSize = 16;
	public const int ResultSize = 128;

	protected const int MaximumBuffers = 24;

	private const int SettingsStart = 32;
	private const int NoMix = int.MaxValue;
	private const byte EnabledStatus = 3;
	private const byte DisabledStatus = 4;

	private enum Usage
	{
		Unused,
		New,
		Enabled,
		Disabled,
	}

	protected enum Change : byte
	{
		Created,
		Changed,
		None,
	}

	protected readonly GuestMemory Memory;
	protected readonly byte[] Settings = new byte[DataSize - SettingsStart];
	private Usage _usage;
	private Change _change;
	private bool _isUnmapped;

	public EffectKind Kind { get; }
	public int MixId { get; private set; } = NoMix;
	public int Order { get; private set; } = -1;
	protected bool IsEnabled { get; private set; }
	protected virtual bool UsesMemory => false;
	protected virtual int StatusOffset => -1;

	public RendererEffect( GuestMemory memory, EffectKind kind )
	{
		Memory = memory;
		Kind = kind;
	}

	public static RendererEffect Create( GuestMemory memory, RendererLayout layout, EffectKind kind )
	{
		if ( kind > EffectKind.Compressor )
			EmuLog.Write( LogCategory.Core, LogLevel.Stub, $"Audio effect {(int)kind} is not supported" );

		return kind switch
		{
			EffectKind.Mix => new MixEffect( memory ),
			EffectKind.Shared => new SharedEffect( memory ),
			EffectKind.Delay => new DelayEffect( memory, layout ),
			EffectKind.Reverb => new ReverbEffect( memory, layout ),
			EffectKind.RoomReverb => new RoomReverbEffect( memory, layout ),
			EffectKind.Filter => new FilterEffect( memory, layout ),
			EffectKind.Limiter => new LimiterEffect( memory ),
			EffectKind.Capture => new CaptureEffect( memory ),
			EffectKind.Compressor => new CompressorEffect( memory ),
			_ => new RendererEffect( memory, kind ),
		};
	}

	public void Update( ReadOnlySpan<byte> data )
	{
		ReadOnlySpan<byte> settings = data[SettingsStart..];
		if ( !Accepts( settings ) )
			return;

		bool isNew = data[1] != 0;
		IsEnabled = data[2] != 0;
		MixId = RendererData.ReadInt32( data, 4 );
		Order = RendererData.ReadInt32( data, 24 );
		settings.CopyTo( Settings );
		if ( StatusOffset >= 0 )
			_change = (Change)Math.Min( (byte)_change, settings[StatusOffset] );
		if ( UsesMemory && (isNew || _isUnmapped) )
		{
			_usage = Usage.New;
			_change = Change.Created;
			_isUnmapped = !Attach( RendererData.ReadUInt64( data, 8 ), RendererData.ReadUInt64( data, 16 ) );
		}

		if ( isNew )
			ResetResult();
	}

	public void WriteStatus( Span<byte> status, bool isStarted )
	{
		bool isEnabled = isStarted ? _usage != Usage.Disabled : _usage == Usage.New;
		status[0] = isEnabled ? EnabledStatus : DisabledStatus;
	}

	public virtual void WriteResult( Span<byte> result )
	{
	}

	public void Process( MixBuffers buffers )
	{
		if ( _isUnmapped )
			return;

		Apply( buffers );
		_usage = IsEnabled ? Usage.Enabled : Usage.Disabled;
	}

	protected virtual bool Accepts( ReadOnlySpan<byte> settings ) => Kind is > EffectKind.None and <= EffectKind.Compressor;

	protected virtual bool Attach( ulong address, ulong size ) => RendererData.IsMapped( Memory, address, size );

	protected virtual void Apply( MixBuffers buffers )
	{
	}

	protected virtual void ResetResult()
	{
	}

	protected Change TakeChange()
	{
		Change change = _change;
		_change = Change.None;
		return change;
	}

	protected int ReadInteger( int offset ) => RendererData.ReadInt32( Settings, offset );

	protected float ReadFloat( int offset ) => RendererData.ReadSingle( Settings, offset );

	protected static void Copy( float[] source, float[] target )
	{
		if ( source != target )
			source.CopyTo( target, 0 );
	}
}
