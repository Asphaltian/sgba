namespace Emulotl;

public abstract class GameScript : Component
{
	private static EmulatorComponent Emulator => EmulatorComponent.Current;

	private IMemoryBus _memory;

	public long Frame { get; private set; }

	public string SystemId => Emulator.Profile.Id;
	public string GameCode => Emulator.Rom.GameCode;
	public string GameTitle => Emulator.Rom.DisplayTitle;

	private IMemoryBus Memory => _memory ?? throw new InvalidOperationException( "Memory can only be used in OnFrame" );

	public byte Read8( long address ) => Memory.Read8( (uint)address );
	public ushort Read16( long address ) => Memory.Read16( (uint)address );
	public uint Read32( long address ) => Memory.Read32( (uint)address );
	public void Write8( long address, long value ) => Memory.Write8( (uint)address, (byte)value );
	public void Write16( long address, long value ) => Memory.Write16( (uint)address, (ushort)value );
	public void Write32( long address, long value ) => Memory.Write32( (uint)address, (uint)value );

	public bool IsPressed( string button ) => Emulator.IsButtonPressed( button );
	public void Press( string button ) => Emulator.PressButton( button );

	protected virtual void OnFrame() { }

	internal void RunFrame( IMemoryBus memory )
	{
		_memory = memory;
		Frame++;
		try
		{
			OnFrame();
		}
		catch ( Exception ex )
		{
			Log.Error( ex, $"[Emulotl] {GetType().Name} was stopped: {ex.Message}" );
			Enabled = false;
		}
		finally
		{
			_memory = null;
		}
	}
}
