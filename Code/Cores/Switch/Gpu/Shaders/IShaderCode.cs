namespace Emulotl.Switch;

public interface IShaderCode
{
	ulong Read( int address );

	uint ReadConstant( int offset );
}
