using EnterpriseKnowledgePlatform.Contracts;

namespace EnterpriseKnowledgePlatform.Contracts;

public class ConnectorResolver
{
    private readonly IEnumerable<IConnector> _connectors;

    public ConnectorResolver(IEnumerable<IConnector> connectors)
    {
        _connectors = connectors;
    }

    public IConnector Resolve(string sourceType)
    {
        var connector = _connectors.FirstOrDefault(c => c.CanHandle(sourceType));
        if (connector == null)
            throw new ArgumentException($"No connector found for source type: {sourceType}");
        return connector;
    }
}