using System.Threading;

namespace Emulotl;

internal static class SemaphoreExtensions
{
	public static void Signal( this SemaphoreSlim semaphore, int limit = 1 )
	{
		lock ( semaphore )
		{
			if ( semaphore.CurrentCount < limit )
				semaphore.Release();
		}
	}
}
