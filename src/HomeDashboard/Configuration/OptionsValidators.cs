using System.Net;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Configuration;

internal sealed class NetworkAccessOptionsValidator : IValidateOptions<NetworkAccessOptions>
{
    public ValidateOptionsResult Validate(string? name, NetworkAccessOptions options)
    {
        var invalid = options.AllowedNetworks.Where(cidr => !IPNetwork.TryParse(cidr, out _)).ToList();
        return invalid.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"NetworkAccess:AllowedNetworks has invalid CIDR entries: {string.Join(", ", invalid)}");
    }
}

internal sealed class TransitOptionsValidator : IValidateOptions<TransitOptions>
{
    public ValidateOptionsResult Validate(string? name, TransitOptions options)
    {
        var failures = options.Stops
            .Select((stop, index) => (stop, index))
            .Where(x => string.IsNullOrWhiteSpace(x.stop.Name) && x.stop.SiteId is null)
            .Select(x => $"Transit:Stops:{x.index} needs a Name or a SiteId.")
            .ToList();

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class ConsumptionOptionsValidator : IValidateOptions<ConsumptionOptions>
{
    public ValidateOptionsResult Validate(string? name, ConsumptionOptions options) =>
        options.Source == ConsumptionSourceKind.HomeWizard && string.IsNullOrWhiteSpace(options.HomeWizardHost)
            ? ValidateOptionsResult.Fail("Consumption:HomeWizardHost is required when Consumption:Source is HomeWizard.")
            : ValidateOptionsResult.Success;
}
