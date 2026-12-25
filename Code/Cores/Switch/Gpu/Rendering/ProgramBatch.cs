namespace Emulotl.Switch;

public sealed record ProgramBatch( ShaderProgram[] Programs, PipelineVariant[] Variants )
{
	public static ProgramBatch Describe( ShaderProgram[] programs )
		=> new( programs, programs.SelectMany( GetVariants ).OrderBy( entry => entry.Order ).Select( entry => entry.Variant ).ToArray() );

	private static IEnumerable<(PipelineVariant Variant, int Order)> GetVariants( ShaderProgram program )
	{
		IEnumerable<PipelineVariant> variants = program.IsCompute
			? program.Pipelines.Select( pipeline => new PipelineVariant( pipeline, default ) )
			: program.Pipelines.SelectMany( pipeline => pipeline.Targets, ( pipeline, target ) => new PipelineVariant( pipeline, target ) );
		return variants.Select( ( variant, i ) => (variant, i) );
	}

	public ProgramBatch Take( Range range )
	{
		ShaderProgram[] programs = Programs[range];
		return new ProgramBatch( programs, Variants.Where( variant => programs.Contains( variant.Pipeline.Program ) ).ToArray() );
	}
}
