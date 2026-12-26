using System.Buffers.Binary;
using System.IO;

namespace Emulotl.Switch;

public sealed class ShaderCache
{
	private sealed class GuestCode( GpuMemory memory, ulong address, BufferRange constants ) : IShaderCode
	{
		public int Size { get; private set; }
		public List<int> JumpOffsets { get; } = new();
		public List<uint> Jumps { get; } = new();

		public ulong Read( int offset )
		{
			Size = Math.Max( Size, offset + ShaderInstruction.Size );
			return memory.Read64( address + (ulong)offset );
		}

		public uint ReadConstant( int offset )
		{
			uint value = ShaderCache.ReadConstant( memory, constants, offset );
			JumpOffsets.Add( offset );
			Jumps.Add( value );
			return value;
		}
	}

	private sealed class StoredCode( byte[] code, int start, uint[] jumps ) : IShaderCode
	{
		private int _next;

		public ulong Read( int offset )
		{
			if ( start + offset + ShaderInstruction.Size > code.Length )
				throw new EndOfStreamException( "A stored shader is too short" );
			return BinaryPrimitives.ReadUInt64LittleEndian( code.AsSpan( start + offset ) );
		}

		public uint ReadConstant( int offset ) => _next < jumps.Length ? jumps[_next++] : throw new EndOfStreamException( "A stored jump table is too short" );
	}

	private sealed class Entry
	{
		public int Size { get; init; }
		public ulong Hash { get; init; }
		public TranslatedShader Shader { get; init; }
		public int[] JumpOffsets { get; init; }
		public int Version { get; set; }
		public int Changes { get; set; }
		public Entry Next { get; init; }

		public bool HasJumps( GpuMemory memory, in BufferRange constants )
		{
			for ( int i = 0; i < JumpOffsets.Length; i++ )
			{
				if ( ReadConstant( memory, constants, JumpOffsets[i] ) != Shader.Jumps[i] )
					return false;
			}

			return true;
		}
	}

	private const ulong HashStart = 0xCBF29CE484222325;

	private readonly Dictionary<ulong, Entry> _entries = new();
	private readonly Dictionary<(ShaderStage, int, ulong), TranslatedShader> _byCode = new();
	private readonly List<FeedbackLayout> _feedback = new();

	public FeedbackLayout GetFeedback( ReadOnlySpan<uint> words )
	{
		foreach ( FeedbackLayout known in _feedback )
		{
			if ( words.SequenceEqual( known.Words ) )
				return known;
		}

		FeedbackLayout layout = new( _feedback.Count + 1, words.ToArray() );
		_feedback.Add( layout );
		return layout;
	}

	private static uint ReadConstant( GpuMemory memory, in BufferRange constants, int offset )
		=> offset < (int)constants.Size ? memory.Read32( constants.Address + (ulong)offset ) : 0;

	public TranslatedShader Get( GpuMemory memory, ShaderStage stage, ulong address, in BufferRange constants, ComputeMemory compute = default )
	{
		_entries.TryGetValue( address, out Entry first );
		for ( Entry entry = first; entry is not null; entry = entry.Next )
		{
			if ( !entry.HasJumps( memory, constants ) )
				continue;
			if ( entry.Changes == memory.Changes )
				return entry.Shader;

			int version = BufferCache.Watch( memory, address, (ulong)entry.Size );
			if ( version != entry.Version )
			{
				memory.Guest.Settle( version );
				if ( Hash( memory, address, entry.Size ) != entry.Hash )
					continue;
			}

			entry.Version = version;
			entry.Changes = memory.Changes;
			return entry.Shader;
		}

		int start = GetStart( stage );
		uint[] header = new uint[ShaderHeader.Size / 4];
		memory.ReadWords( address, header.AsSpan( 0, start / 4 ) );
		GuestCode code = new( memory, address + (ulong)start, constants );
		TranslatedShader shader = ShaderTranslator.Translate( stage, stage == ShaderStage.Compute ? new ShaderHeader( compute.Local ) : new ShaderHeader( header ), code );

		int size = start + code.Size;
		int watched = BufferCache.Watch( memory, address, (ulong)size );
		memory.Guest.Settle( watched );
		ulong hash = Hash( memory, address, size );
		shader.Jumps = code.Jumps.ToArray();
		ulong key = Mix( Mix( hash, shader.Jumps ), (uint)compute.Shared );
		if ( _byCode.TryGetValue( (stage, size, key), out TranslatedShader known ) )
			shader = known;
		else
			Register( shader, size, key, memory, address, compute );
		_entries[address] = new Entry { Size = size, Hash = hash, Shader = shader, JumpOffsets = code.JumpOffsets.ToArray(), Version = watched, Changes = memory.Changes, Next = first };
		return shader;
	}

	private static int GetStart( ShaderStage stage ) => stage == ShaderStage.Compute ? 0 : ShaderHeader.Size;

	private void Register( TranslatedShader shader, int size, ulong hash, GpuMemory memory, ulong address, ComputeMemory compute )
	{
		shader.Memory = compute;
		shader.Code = new byte[size];
		memory.Read( address, shader.Code );
		Register( shader, hash );
	}

	private void Register( TranslatedShader shader, ulong hash )
	{
		_byCode[(shader.Stage, shader.Code.Length, hash)] = shader;
		shader.Id = _byCode.Count;
	}

	public TranslatedShader Add( ShaderStage stage, byte[] code, uint[] jumps, ComputeMemory compute )
	{
		ShaderHeader header = stage == ShaderStage.Compute ? new ShaderHeader( compute.Local ) : ReadHeader( code );
		TranslatedShader shader = ShaderTranslator.Translate( stage, header, new StoredCode( code, GetStart( stage ), jumps ) );
		shader.Code = code;
		shader.Jumps = jumps;
		shader.Memory = compute;
		ulong hash = HashStart;
		for ( int i = 0; i < code.Length; i += 8 )
			hash = Mix( hash, BinaryPrimitives.ReadUInt64LittleEndian( code.AsSpan( i ) ) );
		Register( shader, Mix( Mix( hash, jumps ), (uint)compute.Shared ) );
		return shader;
	}

	private static ShaderHeader ReadHeader( byte[] code )
	{
		uint[] words = new uint[ShaderHeader.Size / 4];
		for ( int i = 0; i < words.Length; i++ )
			words[i] = BinaryPrimitives.ReadUInt32LittleEndian( code.AsSpan( i * 4 ) );
		return new ShaderHeader( words );
	}

	private static ulong Mix( ulong hash, ulong value ) => (hash ^ value) * 0x100000001B3 ^ hash >> 29;

	private static ulong Mix( ulong hash, uint[] jumps )
	{
		foreach ( uint jump in jumps )
			hash = Mix( hash, jump );
		return hash;
	}

	private static ulong Hash( GpuMemory memory, ulong address, int size )
	{
		ulong hash = HashStart;
		for ( int i = 0; i < size; i += 8 )
			hash = Mix( hash, memory.Read64( address + (ulong)i ) );
		return hash;
	}
}
