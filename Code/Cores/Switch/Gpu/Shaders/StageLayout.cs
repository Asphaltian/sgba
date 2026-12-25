namespace Emulotl.Switch;

public sealed class StageLayout
{
	public const int TextureSize = 3;
	public const int StorageSize = 2;

	public int[] Uniforms { get; } = new int[TranslatedShader.UniformSlots];
	public int Storages { get; }
	public int Textures { get; }
	public int End { get; }

	public StageLayout( TranslatedShader shader, int start )
	{
		for ( int i = 0; i < Uniforms.Length; i++ )
			Uniforms[i] = shader.UniformSizes[i] > 0 ? start++ : -1;
		Storages = start;
		Textures = Storages + shader.Storages.Count * StorageSize;
		End = Textures + shader.Textures.Count * TextureSize;
	}
}
