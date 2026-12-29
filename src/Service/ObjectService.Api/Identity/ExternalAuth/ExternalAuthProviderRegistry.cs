namespace ObjectService.Identity.ExternalAuth;

public sealed class ExternalAuthProviderRegistry : IExternalAuthProviderRegistry
{
	private readonly Dictionary<string, IExternalIdentityProvider> _providers;

	public ExternalAuthProviderRegistry(IEnumerable<IExternalIdentityProvider> providers)
	{
		_providers = providers.ToDictionary(p => p.Descriptor.Key, StringComparer.OrdinalIgnoreCase);
		Providers = [.. _providers.Values
			.Select(p => p.Descriptor)
			.OrderBy(d => d.Key, StringComparer.Ordinal)];
	}

	public IReadOnlyList<ExternalAuthProviderDescriptor> Providers { get; }

	public ExternalAuthProviderDescriptor? Find(string providerKey) =>
		_providers.TryGetValue(providerKey, out var provider) ? provider.Descriptor : null;

	public IExternalIdentityProvider? FindIdentityProvider(string providerKey) =>
		_providers.TryGetValue(providerKey, out var provider) ? provider : null;

	public IExternalIdentityProvider? FindByScheme(string scheme) =>
		_providers.Values.FirstOrDefault(p => string.Equals(p.Descriptor.Scheme, scheme, StringComparison.Ordinal));
}
