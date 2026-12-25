namespace Emulotl.Switch;

public static class Vp9Edge
{
	private const int Length = 8;
	private const int WideReach = 8;

	public static void FilterNarrow( byte[] plane, int start, int across, int along, int edge, int inside, int steep )
	{
		for ( int i = 0; i < Length; i++, start += along )
		{
			int p3 = plane[start - across * 4];
			int p2 = plane[start - across * 3];
			int p1 = plane[start - across * 2];
			int p0 = plane[start - across];
			int q0 = plane[start];
			int q1 = plane[start + across];
			int q2 = plane[start + across * 2];
			int q3 = plane[start + across * 3];
			if ( IsFiltered( p3, p2, p1, p0, q0, q1, q2, q3, edge, inside ) )
				Adjust( plane, start, across, p1, p0, q0, q1, steep );
		}
	}

	public static void FilterMiddle( byte[] plane, int start, int across, int along, int edge, int inside, int steep )
	{
		for ( int i = 0; i < Length; i++, start += along )
		{
			int p3 = plane[start - across * 4];
			int p2 = plane[start - across * 3];
			int p1 = plane[start - across * 2];
			int p0 = plane[start - across];
			int q0 = plane[start];
			int q1 = plane[start + across];
			int q2 = plane[start + across * 2];
			int q3 = plane[start + across * 3];
			if ( !IsFiltered( p3, p2, p1, p0, q0, q1, q2, q3, edge, inside ) )
				continue;

			if ( IsFlat( p3, p2, p1, p0, q0, q1, q2, q3 ) )
				Smooth( plane, start, across, p3, p2, p1, p0, q0, q1, q2, q3 );
			else
				Adjust( plane, start, across, p1, p0, q0, q1, steep );
		}
	}

	public static void FilterWide( byte[] plane, int start, int across, int along, int edge, int inside, int steep )
	{
		for ( int i = 0; i < Length; i++, start += along )
		{
			int p3 = plane[start - across * 4];
			int p2 = plane[start - across * 3];
			int p1 = plane[start - across * 2];
			int p0 = plane[start - across];
			int q0 = plane[start];
			int q1 = plane[start + across];
			int q2 = plane[start + across * 2];
			int q3 = plane[start + across * 3];
			if ( !IsFiltered( p3, p2, p1, p0, q0, q1, q2, q3, edge, inside ) )
				continue;

			if ( !IsFlat( p3, p2, p1, p0, q0, q1, q2, q3 ) )
				Adjust( plane, start, across, p1, p0, q0, q1, steep );
			else if ( IsWideFlat( plane, start, across, p0, q0 ) )
				SmoothWide( plane, start, across );
			else
				Smooth( plane, start, across, p3, p2, p1, p0, q0, q1, q2, q3 );
		}
	}

	private static bool IsFiltered( int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3, int edge, int inside )
		=> Math.Abs( p0 - q0 ) * 2 + (Math.Abs( p1 - q1 ) >> 1) <= edge
			&& Math.Abs( p1 - p0 ) <= inside && Math.Abs( q1 - q0 ) <= inside
			&& Math.Abs( p2 - p1 ) <= inside && Math.Abs( q2 - q1 ) <= inside
			&& Math.Abs( p3 - p2 ) <= inside && Math.Abs( q3 - q2 ) <= inside;

	private static bool IsNear( int first, int second ) => (uint)(first - second + 1) <= 2;

	private static bool IsFlat( int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3 )
		=> IsNear( p1, p0 ) && IsNear( q1, q0 ) && IsNear( p2, p0 ) && IsNear( q2, q0 ) && IsNear( p3, p0 ) && IsNear( q3, q0 );

	private static bool IsWideFlat( byte[] plane, int start, int across, int p0, int q0 )
	{
		for ( int distance = 4; distance < WideReach; distance++ )
		{
			if ( !IsNear( plane[start - across * (distance + 1)], p0 ) || !IsNear( plane[start + across * distance], q0 ) )
				return false;
		}

		return true;
	}

	private static int Limit( int value ) => Math.Clamp( value, sbyte.MinValue, sbyte.MaxValue );

	private static byte Clip( int value ) => (byte)Math.Clamp( value, 0, byte.MaxValue );

	private static void Adjust( byte[] plane, int start, int across, int p1, int p0, int q0, int q1, int steep )
	{
		bool isSteep = Math.Abs( p1 - p0 ) > steep || Math.Abs( q1 - q0 ) > steep;
		int change = Limit( (isSteep ? Limit( p1 - q1 ) : 0) + 3 * (q0 - p0) );
		int after = Limit( change + 4 ) >> 3;
		int before = Limit( change + 3 ) >> 3;
		plane[start] = Clip( q0 - after );
		plane[start - across] = Clip( p0 + before );
		if ( isSteep )
			return;

		int outer = after + 1 >> 1;
		plane[start + across] = Clip( q1 - outer );
		plane[start - across * 2] = Clip( p1 + outer );
	}

	private static void Smooth( byte[] plane, int start, int across, int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3 )
	{
		int sum = p3 * 3 + p2 * 2 + p1 + p0 + q0 + 4;
		plane[start - across * 3] = (byte)(sum >> 3);
		sum += p1 + q1 - p3 - p2;
		plane[start - across * 2] = (byte)(sum >> 3);
		sum += p0 + q2 - p3 - p1;
		plane[start - across] = (byte)(sum >> 3);
		sum += q0 + q3 - p3 - p0;
		plane[start] = (byte)(sum >> 3);
		sum += q1 + q3 - p2 - q0;
		plane[start + across] = (byte)(sum >> 3);
		sum += q2 + q3 - p1 - q1;
		plane[start + across * 2] = (byte)(sum >> 3);
	}

	private static void SmoothWide( byte[] plane, int start, int across )
	{
		Span<byte> line = stackalloc byte[WideReach * 2];
		int first = start - across * WideReach;
		for ( int i = 0, position = first; i < line.Length; i++, position += across )
			line[i] = plane[position];

		int sum = line[0] * 6 + line[0] + line[1] + 8;
		for ( int i = 1; i <= WideReach; i++ )
			sum += line[i];

		int last = line.Length - 1;
		for ( int i = 1, position = first + across; i < last; i++, position += across )
		{
			plane[position] = (byte)(sum >> 4);
			sum += line[i + 1] - line[i] + line[Math.Min( i + WideReach, last )] - line[Math.Max( i - 7, 0 )];
		}
	}
}
