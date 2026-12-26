namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private readonly List<GameScript> _scripts = new();
	private int _scriptKeys;

	public void SetScript( TypeDescription type, bool isOn )
	{
		GameScript running = _scripts.Find( script => script.GetType() == type.TargetType );
		if ( isOn == running.IsValid() )
			return;

		if ( isOn )
			_scripts.Add( (GameScript)Components.Create( type ) );
		else
			StopScript( running );
	}

	public bool IsButtonPressed( string button ) => (_inputKeys & GetButtonMask( button )) != 0;

	public void PressButton( string button ) => _scriptKeys |= GetButtonMask( button );

	private int GetButtonMask( string button )
	{
		int index = Array.FindIndex( Profile.Buttons, known => known.Name == button );
		return index >= 0 ? 1 << index : throw new ArgumentException( $"The {Profile.DisplayName} has no button named {button}" );
	}

	private void StopScript( GameScript script )
	{
		_scripts.Remove( script );
		script.Destroy();
	}

	private void StopScripts()
	{
		while ( _scripts.Count > 0 )
			StopScript( _scripts[^1] );
		_scriptKeys = 0;
	}

	private void RunScripts( IEmulatorCore core )
	{
		if ( _scripts.Count == 0 )
			return;

		_scriptKeys = 0;
		EnterCore( core );
		try
		{
			foreach ( GameScript script in _scripts )
			{
				if ( script.Active )
					script.RunFrame( core.Memory );
			}
		}
		finally
		{
			_coreGate.Release();
		}
	}
}
