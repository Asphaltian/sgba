namespace Emulotl.Switch;

public sealed class MotionSensor
{
	private const float Gravity = 9.80665f;
	private const float DeadZone = 1f;
	private const float DegreeScale = 0.0027f;
	private const float Precision = 1000f;
	private const float FrameTime = (float)Kernel.CyclesPerFrame / Kernel.CyclesPerSecond;
	private const float FilterStep = 0.45f * FrameTime;

	private Vector3 _turned;
	private float _x;
	private float _y;
	private float _z;
	private float _w = 1f;

	public Vector3 Acceleration { get; private set; } = new( 0f, 0f, -1f );
	public Vector3 AngularVelocity { get; private set; }
	public Vector3 Angle { get; private set; }

	public void Update( Vector3 acceleration, Vector3 angularVelocity )
	{
		if ( acceleration.IsNearZeroLength )
			return;

		Vector3 force = new Vector3( acceleration.x, -acceleration.z, acceleration.y ) / Gravity;
		Vector3 degrees = new Vector3( angularVelocity.x, -angularVelocity.z, angularVelocity.y ) * (180f / MathF.PI);
		if ( degrees.Length < DeadZone )
			degrees = Vector3.Zero;

		_turned += degrees * FrameTime;
		Acceleration = Truncate( -force );
		AngularVelocity = Truncate( degrees * DegreeScale );
		Angle = Truncate( _turned * DegreeScale );
		Turn( force.Normal, degrees * (MathF.PI / 180f) );
	}

	public (Vector3 X, Vector3 Y, Vector3 Z) GetDirection() => (
		new Vector3( 1f - 2f * (_y * _y + _z * _z), 2f * (_x * _y + _z * _w), 2f * (_x * _z - _y * _w) ),
		new Vector3( 2f * (_x * _y - _z * _w), 1f - 2f * (_x * _x + _z * _z), 2f * (_y * _z + _x * _w) ),
		new Vector3( 2f * (_x * _z + _y * _w), 2f * (_y * _z - _x * _w), 1f - 2f * (_x * _x + _y * _y) ));

	private void Turn( Vector3 up, Vector3 radians )
	{
		Vector3 expected = new( 2f * (_x * _z - _w * _y), 2f * (_w * _x + _y * _z), _w * _w - _x * _x - _y * _y + _z * _z );
		Vector3 rate = radians + Vector3.Cross( up, expected );
		float w = _w + (-_x * rate.x - _y * rate.y - _z * rate.z) * FilterStep;
		float x = _x + (w * rate.x + _y * rate.z - _z * rate.y) * FilterStep;
		float y = _y + (w * rate.y - _x * rate.z + _z * rate.x) * FilterStep;
		float z = _z + (w * rate.z + _x * rate.y - _y * rate.x) * FilterStep;
		float scale = 1f / MathF.Sqrt( x * x + y * y + z * z + w * w );
		if ( float.IsFinite( scale ) )
			(_x, _y, _z, _w) = (x * scale, y * scale, z * scale, w * scale);
	}

	private static Vector3 Truncate( Vector3 value )
		=> new( MathF.Truncate( value.x * Precision ) / Precision, MathF.Truncate( value.y * Precision ) / Precision, MathF.Truncate( value.z * Precision ) / Precision );
}
