namespace Emulotl.Switch;

public sealed class ServiceDomain
{
	private readonly List<Service> _services = new();
	private int _sessions;

	public uint Add( Service service )
	{
		int index = _services.IndexOf( null );
		if ( index < 0 )
		{
			index = _services.Count;
			_services.Add( null );
		}

		_services[index] = service;
		return (uint)index + 1;
	}

	public Service Get( uint id ) => id > 0 && id <= _services.Count ? _services[(int)id - 1] : null;

	public void Close( uint id )
	{
		if ( Get( id ) is not { } service )
			return;

		_services[(int)id - 1] = null;
		service.OnClosed();
	}

	public void AddSession() => _sessions++;

	public void RemoveSession()
	{
		if ( --_sessions > 0 )
			return;

		for ( int i = _services.Count; i > 0; i-- )
			Close( (uint)i );
	}
}

public sealed class Session : KernelObject
{
	private readonly SharedService _shared;

	public Service Service => _shared.Service;
	public ServiceDomain Domain { get; private set; }

	public Session( Service service ) : this( new SharedService( service ), null ) { }

	private Session( SharedService shared, ServiceDomain domain )
	{
		_shared = shared;
		_shared.Users++;
		Domain = domain;
		Domain?.AddSession();
	}

	public Session Clone() => new( _shared, Domain );

	public uint ConvertToDomain()
	{
		Domain = new ServiceDomain();
		Domain.AddSession();
		_shared.IsOwnedByDomain = true;
		return Domain.Add( Service );
	}

	protected override void OnClosed()
	{
		Domain?.RemoveSession();
		if ( --_shared.Users == 0 && !_shared.IsOwnedByDomain )
			Service.OnClosed();
	}

	private sealed class SharedService( Service service )
	{
		public readonly Service Service = service;
		public int Users;
		public bool IsOwnedByDomain;
	}
}
