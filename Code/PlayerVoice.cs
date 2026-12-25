using Sandbox.Audio;

namespace Emulotl;

public sealed class PlayerVoice
{
	public const string PushToTalkAction = "Voice";

	private readonly MicrophoneTap _tap = new();
	private Voice _voice;
	private Mixer _mixer;
	private bool _networked;

	public void Update( MicrophoneInput microphone )
	{
		bool networked = Networking.IsActive && !Networking.IsConnecting;
		if ( _networked != networked || (microphone == null && !networked) )
			Stop();
		if ( microphone == null && !networked )
			return;

		if ( !_voice.IsValid() )
			CreateVoice( networked );
		Connect( microphone );
	}

	public void Stop()
	{
		Connect( null );
		if ( _voice.IsValid() )
			_voice.GameObject.Destroy();
		_voice = null;
	}

	private void CreateVoice( bool networked )
	{
		var holder = new GameObject( "Voice" );
		_voice = holder.AddComponent<Voice>();
		_voice.Mode = Voice.ActivateMode.PushToTalk;
		_voice.PushToTalkInput = PushToTalkAction;
		_voice.WorldspacePlayback = false;
		_voice.LipSync = false;

		_networked = networked;
		if ( !networked )
			return;

		holder.NetworkSpawn();
		holder.Network.SetOrphanedMode( NetworkOrphaned.Destroy );
	}

	private void Connect( MicrophoneInput microphone )
	{
		_tap.Connect( microphone );
		if ( microphone == null )
		{
			_mixer?.Destroy();
			_mixer = null;
		}
		else
		{
			_mixer ??= CreateMixer();
		}

		if ( !_voice.IsValid() )
			return;

		_voice.Loopback = _mixer != null;
		_voice.TargetMixer = _mixer ?? VoiceMixer;
	}

	private static Mixer VoiceMixer => Mixer.FindMixerByName( Mixer.Voice.Name );

	private Mixer CreateMixer()
	{
		Mixer mixer = VoiceMixer.AddChild();
		mixer.Name = $"Microphone {mixer.Id}";
		mixer.Spatializing = 0f;
		mixer.DistanceAttenuation = 0f;
		mixer.Occlusion = 0f;
		mixer.Reverb = 0f;
		mixer.AirAbsorption = 0f;
		mixer.Doppler = 0f;
		mixer.AddProcessor( _tap );
		return mixer;
	}
}
