using Emulotl.Gb;
using Emulotl.Gba;
using Emulotl.Nds;
using Emulotl.Switch;

namespace Emulotl;

public static class EmulatorSystems
{
	private static bool _registered;

	public static void EnsureRegistered()
	{
		if ( _registered )
			return;

		_registered = true;
		SystemRegistry.Register( GbSystem.Profile );
		SystemRegistry.Register( GbSystem.ColorProfile );
		SystemRegistry.Register( GbaSystem.Profile );
		SystemRegistry.Register( NdsSystem.Profile );
		SystemRegistry.Register( SwitchSystem.Profile );
	}
}
