import sbox.compute.v1;

RWStructuredBuffer<uint> Heap;

int2 uSource;
int2 uTarget;
int uCount;
int uHasTargets;
int uHasSources;

uint Join( int2 place )
{
	return uint(place.x) << 12 | uint(place.y);
}

[numthreads( 64, 1, 1 )]
[shader( "compute" )]
void MainCs( uint3 id : SV_DispatchThreadID )
{
	if ( id.x >= uint(uCount) )
		return;

	uint source = Join( uSource );
	uint target = Join( uTarget );
	if ( uHasTargets == 0 )
	{
		Heap[target + id.x] = Heap[source + id.x];
		return;
	}

	uint value = Heap[source + id.x * 2u + 1u];
	Heap[target + Heap[source + id.x * 2u]] = uHasSources != 0 ? Heap[value] : value;
}
