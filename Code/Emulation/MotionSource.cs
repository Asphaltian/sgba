namespace Emulotl;

public readonly record struct MotionState( int TiltX, int TiltY, int GyroZ );

public sealed class MotionSource
{
	private const int GyroSteps = 100;
	private const float GyroSensitivity = 2.2e9f;
	private const int AccelerometerScale = -0x2000000;
	private const int AxisScale = 0x3800;

	private readonly float[] _history = new float[GyroSteps];
	private int _historyIndex;
	private Vector2 _lastStick;
	private float _stickRotation;

	public MotionState Sample()
	{
		InputMotionData motion = Input.MotionData;
		if ( !motion.Accelerometer.IsNearZeroLength )
		{
			return new MotionState(
				(int)(motion.Accelerometer.x * AccelerometerScale),
				(int)(motion.Accelerometer.z * AccelerometerScale),
				(int)(motion.Gyroscope.yaw / -20f * GyroSensitivity) );
		}

		return new MotionState(
			ReadAxis( InputAnalog.RightStickX ) * AxisScale,
			ReadAxis( InputAnalog.RightStickY ) * AxisScale,
			(int)(SampleStickRotation() * GyroSensitivity) );
	}

	private static int ReadAxis( InputAnalog axis ) => (int)(Input.GetAnalog( axis ) * short.MaxValue);

	private float SampleStickRotation()
	{
		var stick = new Vector2( ReadAxis( InputAnalog.LeftStickX ), ReadAxis( InputAnalog.LeftStickY ) );
		float theta = MathF.Atan2( stick.y, stick.x ) - MathF.Atan2( _lastStick.y, _lastStick.x );
		if ( theta > MathF.PI )
			theta -= 2f * MathF.PI;
		else if ( theta < -MathF.PI )
			theta += 2f * MathF.PI;

		_lastStick = stick;
		_stickRotation += theta - _history[_historyIndex];
		_history[_historyIndex] = theta;
		_historyIndex = (_historyIndex + 1) % GyroSteps;
		return _stickRotation;
	}
}
