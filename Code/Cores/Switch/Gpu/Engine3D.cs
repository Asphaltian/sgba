namespace Emulotl.Switch;

public readonly record struct BufferRange( ulong Address, uint Size );

public sealed class Engine3D : GpuEngine
{
	public const int StageCount = 5;
	public const int BuffersPerStage = 18;

	private const int ShadowControl = 0x49;
	private const int FirstShadowed = 0x80;
	private const int DrawTextureMethod = 0x42B;
	private const int SyncAction = 0xB2;
	private const int VertexFirst = 0x35D;
	private const int VertexCount = 0x35E;
	private const int DrawArraysFirst = 0x485;
	private const int DrawArraysNext = 0x486;
	private const int Index8 = 0x4C1;
	private const int FirstVertex = 0x50D;
	private const int FirstInstance = 0x50E;
	private const int ResetCounterMethod = 0x54C;
	private const int ConditionAddress = 0x554;
	private const int ConditionMode = 0x556;
	private const int Index32 = 0x57A;
	private const int Index16 = 0x57C;
	private const int DrawEnd = 0x585;
	private const int DrawBegin = 0x586;
	private const int IndexFirst = 0x5F7;
	private const int IndexCount = 0x5F8;
	private const int DrawIndicesFirst = 0x5F9;
	private const int DrawIndicesNext = 0x5FC;
	private const int ClearMethod = 0x674;
	private const int ReportAddress = 0x6C0;
	private const int ReportPayload = 0x6C2;
	private const int ReportControl = 0x6C3;
	private const int FirmwareCall4 = 0x8C4;
	private const int UniformSize = 0x8E0;
	private const int UniformAddress = 0x8E1;
	private const int UniformOffset = 0x8E3;
	private const int FeedbackOffset = 0xE4;
	private const int FeedbackStep = 8;
	private const int UniformData = 0x8E4;
	private const int UniformBind = 0x904;
	private const int UniformBindStep = 8;
	private const int MacroScratch = 0xD00;
	private const uint AlwaysRender = 1;

	private readonly GpuChannel _channel;
	private readonly InlineTransfer _transfer;
	private readonly uint[] _shadow = new uint[MethodCount];
	private readonly List<uint> _inlineIndices = new();
	private DrawParameters _pending;
	private bool _hasPending;
	private bool _isIndexed;
	private bool _isNextInstance;
	private uint _primitive;

	public BufferRange[] Uniforms { get; } = new BufferRange[StageCount * BuffersPerStage];
	public ulong CountAddress { get; set; }
	public uint[] FeedbackOffsets { get; } = new uint[FeedbackLayout.StreamCount];
	public GpuMemory Memory => _channel.Memory;

	public Engine3D( GpuChannel channel )
	{
		_channel = channel;
		_transfer = new InlineTransfer( channel );
		InitialRegisters.Apply( InitialRegisters.Graphics, Registers );
		InitialRegisters.Apply( InitialRegisters.Graphics, _shadow );
		Registers[ConditionMode] = AlwaysRender;
	}

	public override uint Read( int method ) => method == ConditionMode ? 0 : Registers[method];

	public override void Write( int method, uint value )
	{
		if ( method >= FirstShadowed )
		{
			uint mode = Registers[ShadowControl] & 3;
			if ( mode < 2 )
				_shadow[method] = value;
			else if ( mode == 3 )
				value = _shadow[method];
		}

		if ( _hasPending && !IsDrawMethod( method ) && Registers[method] != value )
			Flush();
		Registers[method] = value;
		if ( method >= UniformData && method < UniformData + 16 )
			WriteUniform( value );
		else
			Trigger( method, value );
	}

	public override void WriteMany( int method, ReadOnlySpan<uint> values )
	{
		if ( method == InlineTransfer.DataMethod )
		{
			_transfer.WriteMany( values );
		}
		else if ( method == UniformData )
		{
			Flush();
			foreach ( uint value in values )
				WriteUniform( value );
		}
		else
		{
			base.WriteMany( method, values );
		}
	}

	private static bool IsDrawMethod( int method )
		=> method is DrawBegin or DrawEnd or VertexFirst or VertexCount or FirstVertex or FirstInstance
			or IndexFirst or IndexCount or DrawArraysNext or (>= DrawIndicesNext and < DrawIndicesNext + 3);

	private void Trigger( int method, uint value )
	{
		switch ( method )
		{
			case InlineTransfer.LaunchMethod:
				_transfer.Launch( Registers, value );
				break;
			case InlineTransfer.DataMethod:
				_transfer.Write( value );
				break;
			case SyncAction:
				_channel.AdvancePoint( value );
				break;
			case DrawTextureMethod:
				if ( IsRendering() )
					_channel.Renderer.DrawTexture( this );
				break;
			case DrawArraysFirst:
			case DrawArraysNext:
				Begin( value >> 28, method == DrawArraysNext, true );
				End( false, (int)(value & 0xFFFF), (int)(value >> 16 & 0xFFF) );
				break;
			case DrawIndicesFirst:
			case DrawIndicesFirst + 1:
			case DrawIndicesFirst + 2:
			case DrawIndicesNext:
			case DrawIndicesNext + 1:
			case DrawIndicesNext + 2:
				Begin( value >> 28, method >= DrawIndicesNext, true );
				End( true, (int)(value & 0xFFFF), (int)(value >> 16 & 0xFFF) );
				break;
			case Index8:
				for ( int shift = 0; shift < 32; shift += 8 )
					_inlineIndices.Add( value >> shift & 0xFF );
				break;
			case Index16:
				_inlineIndices.Add( value & 0xFFFF );
				_inlineIndices.Add( value >> 16 );
				break;
			case Index32:
				_inlineIndices.Add( value );
				break;
			case ResetCounterMethod:
				_channel.Renderer.ResetCounter( value );
				break;
			case IndexCount:
				_isIndexed = true;
				break;
			case DrawBegin:
				Begin( value & 0xFFFF, (value & 1 << 26) != 0, (value & 1 << 27) == 0 );
				break;
			case DrawEnd:
				if ( _isIndexed )
					End( true, (int)Registers[IndexFirst], (int)Registers[IndexCount] );
				else
					End( false, (int)Registers[VertexFirst], (int)Registers[VertexCount] );
				_isIndexed = false;
				break;
			case ClearMethod:
				if ( IsRendering() )
					_channel.Renderer.Clear( this, value );
				break;
			case ReportControl:
				Report( value );
				break;
			case FirmwareCall4:
				Registers[MacroScratch] = 1;
				break;
			case FeedbackOffset:
			case FeedbackOffset + FeedbackStep:
			case FeedbackOffset + FeedbackStep * 2:
			case FeedbackOffset + FeedbackStep * 3:
				Flush();
				FeedbackOffsets[(method - FeedbackOffset) / FeedbackStep] = value;
				break;
			case UniformBind:
			case UniformBind + UniformBindStep:
			case UniformBind + UniformBindStep * 2:
			case UniformBind + UniformBindStep * 3:
			case UniformBind + UniformBindStep * 4:
				BindUniform( (method - UniformBind) / UniformBindStep, value );
				break;
		}
	}

	private void WriteUniform( uint value )
	{
		Memory.Write32( Address( UniformAddress ) + Registers[UniformOffset], value );
		Registers[UniformOffset] += 4;
	}

	private void BindUniform( int stage, uint value )
	{
		int slot = (int)(value >> 4 & 31);
		if ( slot < BuffersPerStage )
			Uniforms[stage * BuffersPerStage + slot] = (value & 1) != 0 ? new BufferRange( Address( UniformAddress ), Registers[UniformSize] ) : default;
	}

	private bool IsRendering()
	{
		ulong address = Address( ConditionAddress );
		return Registers[ConditionMode] switch
		{
			0 => false,
			2 => Memory.Read64( address ) != 0,
			3 => Memory.Read64( address ) == Memory.Read64( address + 16 ),
			4 => Memory.Read64( address ) != Memory.Read64( address + 16 ),
			_ => true,
		};
	}

	private void Report( uint value )
	{
		ulong address = Address( ReportAddress );
		uint operation = value & 3;
		if ( operation == 0 )
		{
			Memory.Write32( address, Registers[ReportPayload] );
			return;
		}

		if ( operation != 2 )
			return;

		const int Payload = 0;
		const int FeedbackBytes = 0x1A;

		Flush();
		uint type = value >> 23 & 31;
		_channel.WriteReport( address, type switch
		{
			Payload => Registers[ReportPayload],
			FeedbackBytes => FeedbackOffsets[value >> 5 & 3],
			_ => _channel.Renderer.GetCounter( type, address ),
		} );
	}

	private void Begin( uint primitive, bool isNextInstance, bool isNewDraw )
	{
		_primitive = primitive;
		_isNextInstance = isNextInstance;
		if ( !isNextInstance && isNewDraw )
			Flush();
	}

	private void End( bool isIndexed, int first, int count )
	{
		uint[] inline = null;
		if ( _inlineIndices.Count > 0 )
		{
			inline = _inlineIndices.ToArray();
			_inlineIndices.Clear();
			isIndexed = true;
			first = 0;
			count = inline.Length;
		}

		DrawParameters draw = new()
		{
			Primitive = _primitive,
			IsIndexed = isIndexed,
			First = first,
			Count = count,
			BaseVertex = isIndexed ? (int)Registers[FirstVertex] : 0,
			FirstInstance = (int)Registers[FirstInstance],
			InstanceCount = 1,
			CountAddress = CountAddress,
			InlineIndices = inline,
		};
		if ( _hasPending && _isNextInstance && draw == _pending with { InstanceCount = 1 } )
		{
			_pending.InstanceCount++;
			return;
		}

		Flush();
		_pending = draw;
		_hasPending = true;
	}

	public void Flush()
	{
		if ( !_hasPending )
			return;

		_hasPending = false;
		if ( _pending.Count > 0 && IsRendering() )
			_channel.Renderer.Draw( this, _pending );
	}
}
