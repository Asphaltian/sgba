using System.IO;

namespace Emulotl.Switch;

public sealed class PipelineArchive( BaseFileSystem files, string path )
{
	private const uint Version = 1;

	private enum RecordKind : byte
	{
		Shader,
		Batch,
		Compute,
		Target,
		MultisampledTarget,
		Fill,
		GeometryBatch,
		Jumps,
		SharedMemory,
		Merge,
		Feedback,
	}

	private readonly Dictionary<TranslatedShader, int> _shaders = new();
	private readonly Dictionary<Pipeline, int> _pipelines = new();
	private int _pipelineCount;
	private bool _hasFile;

	public int MergeCount { get; private set; }

	public bool TryLoad( ShaderCache cache, PipelineCache pipelines )
	{
		if ( !files.FileExists( path ) )
			return true;

		List<TranslatedShader> shaders = new();
		List<Pipeline> known = new();
		FeedbackLayout feedback = null;
		uint[] jumps = [];
		int sharedMemory = 0;
		try
		{
			using Stream stream = files.OpenRead( path );
			using BinaryReader reader = new( stream );
			if ( reader.ReadUInt32() != Version )
				return true;

			while ( stream.Position < stream.Length )
			{
				RecordKind kind = (RecordKind)reader.ReadByte();
				if ( kind == RecordKind.Merge )
				{
					MergeCount++;
					continue;
				}

				if ( kind == RecordKind.Jumps )
				{
					jumps = new uint[reader.ReadInt32()];
					for ( int i = 0; i < jumps.Length; i++ )
						jumps[i] = reader.ReadUInt32();
					continue;
				}

				if ( kind == RecordKind.Feedback )
				{
					uint[] words = new uint[FeedbackLayout.WordCount];
					for ( int i = 0; i < words.Length; i++ )
						words[i] = reader.ReadUInt32();
					feedback = cache.GetFeedback( words );
					continue;
				}

				if ( kind == RecordKind.SharedMemory )
				{
					sharedMemory = reader.ReadInt32();
					continue;
				}

				if ( kind == RecordKind.Shader )
				{
					ShaderStage stage = (ShaderStage)reader.ReadByte();
					shaders.Add( cache.Add( stage, reader.ReadBytes( reader.ReadInt32() ), jumps, default ) );
					jumps = [];
					continue;
				}

				if ( kind == RecordKind.Compute )
				{
					Vector3Int size = new( reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32() );
					ComputeMemory memory = new( reader.ReadInt32(), sharedMemory );
					pipelines.Get( cache.Add( ShaderStage.Compute, reader.ReadBytes( reader.ReadInt32() ), jumps, memory ), size );
					jumps = [];
					sharedMemory = 0;
					pipelines.KeepBatch();
					continue;
				}

				if ( kind is RecordKind.Target or RecordKind.MultisampledTarget )
				{
					Pipeline pipeline = known[reader.ReadInt32()];
					ImageFormat color = (ImageFormat)reader.ReadInt32();
					ImageFormat depth = (ImageFormat)reader.ReadInt32();
					bool areLines = reader.ReadBoolean();
					pipeline.AddTarget( new PipelineTarget( color, depth, areLines, kind == RecordKind.Target ? 1 : reader.ReadByte() ) );
					continue;
				}

				if ( kind == RecordKind.Fill )
				{
					known.Add( pipelines.Get( new FillState( reader.ReadUInt32(), reader.ReadBoolean(), reader.ReadUInt32(), reader.ReadUInt32() ) ) );
					pipelines.KeepBasics();
					continue;
				}

				int count = reader.ReadInt32();
				for ( int i = 0; i < count; i++ )
				{
					TranslatedShader vertex = shaders[reader.ReadInt32()];
					TranslatedShader geometry = kind == RecordKind.GeometryBatch ? ReadOptional( reader, shaders ) : null;
					TranslatedShader pixel = ReadOptional( reader, shaders );
					known.Add( pipelines.Get( PipelineState.Read( reader, vertex, geometry, pixel, feedback ) ).Pipeline );
				}

				feedback = null;
				pipelines.KeepBatch();
			}
		}
		catch ( Exception ex ) when ( ex is EndOfStreamException or ArgumentOutOfRangeException )
		{
			EmuLog.Write( LogCategory.Video, LogLevel.Error, $"{path} is damaged: {ex.Message}" );
			MergeCount = 0;
			return false;
		}

		for ( int i = 0; i < shaders.Count; i++ )
			_shaders[shaders[i]] = i;
		for ( int i = 0; i < known.Count; i++ )
			_pipelines[known[i]] = i;
		_pipelineCount = known.Count;
		_hasFile = true;
		return true;
	}

	private static TranslatedShader ReadOptional( BinaryReader reader, List<TranslatedShader> shaders )
	{
		int index = reader.ReadInt32();
		return index < 0 ? null : shaders[index];
	}

	public void Write( List<ShaderProgram[]> batches )
	{
		using MemoryStream stream = new();
		using BinaryWriter writer = new( stream );
		writer.Write( Version );
		foreach ( ShaderProgram[] batch in batches )
		{
			Pipeline[] pipelines = batch.SelectMany( program => program.Pipelines ).ToArray();
			Add( writer, pipelines );
			foreach ( Pipeline pipeline in pipelines.Where( pipeline => pipeline.IsStored ) )
			{
				foreach ( PipelineTarget target in pipeline.Targets )
					Add( writer, pipeline, target );
			}
		}

		files.Save( path, stream.ToArray() );
		_hasFile = true;
	}

	public void Add( Pipeline[] pipelines )
	{
		if ( pipelines.Length == 0 )
			return;

		using Stream stream = files.OpenForWriting( path, _hasFile ? FileMode.Append : FileMode.Create );
		using BinaryWriter writer = new( stream );
		if ( !_hasFile )
			writer.Write( Version );
		_hasFile = true;
		Add( writer, pipelines );
	}

	private void Add( BinaryWriter writer, Pipeline[] pipelines )
	{
		foreach ( Pipeline pipeline in pipelines )
		{
			if ( pipeline.Program.Source is not null )
				AddCompute( writer, pipeline.Program );
			else if ( pipeline.Fill is { } fill )
				AddFill( writer, pipeline, fill );
		}

		foreach ( IGrouping<FeedbackLayout, Pipeline> group in pipelines.Where( pipeline => pipeline.State is not null ).GroupBy( pipeline => pipeline.State.Feedback ) )
			AddBatch( writer, group.Key, group.ToArray() );
	}

	private void AddBatch( BinaryWriter writer, FeedbackLayout feedback, Pipeline[] pipelines )
	{
		foreach ( Pipeline pipeline in pipelines )
		{
			AddShader( writer, pipeline.State.Vertex );
			if ( pipeline.State.Geometry is not null )
				AddShader( writer, pipeline.State.Geometry );
			if ( pipeline.State.Pixel is not null )
				AddShader( writer, pipeline.State.Pixel );
		}

		if ( feedback is not null )
		{
			writer.Write( (byte)RecordKind.Feedback );
			foreach ( uint word in feedback.Words )
				writer.Write( word );
		}

		bool hasGeometry = pipelines.Any( pipeline => pipeline.State.Geometry is not null );
		writer.Write( (byte)(hasGeometry ? RecordKind.GeometryBatch : RecordKind.Batch) );
		writer.Write( pipelines.Length );
		foreach ( Pipeline pipeline in pipelines )
		{
			writer.Write( _shaders[pipeline.State.Vertex] );
			if ( hasGeometry )
				writer.Write( GetIndex( pipeline.State.Geometry ) );
			writer.Write( GetIndex( pipeline.State.Pixel ) );
			pipeline.State.Write( writer );
			_pipelines[pipeline] = _pipelineCount++;
		}
	}

	private int GetIndex( TranslatedShader shader ) => shader is null ? -1 : _shaders[shader];

	public void AddMerges( int count )
	{
		if ( count == 0 )
			return;

		byte[] records = new byte[count];
		Array.Fill( records, (byte)RecordKind.Merge );
		using Stream stream = files.OpenForWriting( path, FileMode.Append );
		stream.Write( records );
	}

	public void Add( PipelineVariant[] variants )
	{
		if ( variants.Length == 0 )
			return;

		using Stream stream = files.OpenForWriting( path, FileMode.Append );
		using BinaryWriter writer = new( stream );
		Add( writer, variants.Select( variant => variant.Pipeline ).Where( pipeline => pipeline.Fill is not null && !_pipelines.ContainsKey( pipeline ) ).Distinct().ToArray() );
		foreach ( (Pipeline pipeline, PipelineTarget target) in variants )
		{
			if ( pipeline.IsStored && !pipeline.Program.IsCompute )
				Add( writer, pipeline, target );
		}
	}

	private void Add( BinaryWriter writer, Pipeline pipeline, PipelineTarget target )
	{
		writer.Write( (byte)(target.Samples == 1 ? RecordKind.Target : RecordKind.MultisampledTarget) );
		writer.Write( _pipelines[pipeline] );
		writer.Write( (int)target.Color );
		writer.Write( (int)target.Depth );
		writer.Write( target.AreLines );
		if ( target.Samples > 1 )
			writer.Write( (byte)target.Samples );
	}

	private void AddFill( BinaryWriter writer, Pipeline pipeline, in FillState fill )
	{
		writer.Write( (byte)RecordKind.Fill );
		writer.Write( fill.ColorMask );
		writer.Write( fill.HasDepth );
		writer.Write( fill.StencilMask );
		writer.Write( fill.StencilValue );
		_pipelines[pipeline] = _pipelineCount++;
	}

	private static void AddCompute( BinaryWriter writer, ShaderProgram program )
	{
		AddJumps( writer, program.Source );
		if ( program.Source.Memory.Shared > 0 )
		{
			writer.Write( (byte)RecordKind.SharedMemory );
			writer.Write( program.Source.Memory.Shared );
		}

		writer.Write( (byte)RecordKind.Compute );
		writer.Write( program.Size.x );
		writer.Write( program.Size.y );
		writer.Write( program.Size.z );
		writer.Write( program.Source.Memory.Local );
		writer.Write( program.Source.Code.Length );
		writer.Write( program.Source.Code );
	}

	private static void AddJumps( BinaryWriter writer, TranslatedShader shader )
	{
		if ( shader.Jumps.Length == 0 )
			return;

		writer.Write( (byte)RecordKind.Jumps );
		writer.Write( shader.Jumps.Length );
		foreach ( uint jump in shader.Jumps )
			writer.Write( jump );
	}

	private void AddShader( BinaryWriter writer, TranslatedShader shader )
	{
		if ( !_shaders.TryAdd( shader, _shaders.Count ) )
			return;

		AddJumps( writer, shader );
		writer.Write( (byte)RecordKind.Shader );
		writer.Write( (byte)shader.Stage );
		writer.Write( shader.Code.Length );
		writer.Write( shader.Code );
	}
}
