using CK.AppIdentity;
using CK.Core;
using System.Linq;

namespace CK.TypeScript;

/// <summary>
/// The "Hosting" client feature: the client is served by its party, under its <see cref="RequestPath"/>, by the "HttpEndpoint"
/// feature of the party (see <see cref="ClientsApplicationExtensions.MapClients"/>). It requires the web build of the
/// client (<see cref="IWebAppBuild"/>: "NgApp" for an Angular application) for its built files and its dev server.
/// <para>
/// Its keys are its model (<see cref="HostingConfiguration"/>: "UseDist") and its options (<see cref="HostingClientOption"/>:
/// "StaticFiles"). The request path and the dev server port of the client are the web build's (<see cref="IWebAppBuild"/>:
/// the model of "NgApp").
/// </para>
/// </summary>
[Requires<HttpEndpointFeatureDriver, IWebAppBuild>]
[PartyClientFeature( "Hosting", TypeActivation.Optional )]
public sealed class HostingClientFeature : ClientFeature
{
    /// <summary>
    /// Initializes a new feature.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="configuration">The "Local:PartyClient:{Name}:Hosting" configuration section.</param>
    /// <param name="model">The configuration model.</param>
    /// <param name="build">The web build of the client.</param>
    public HostingClientFeature( PartyClient client, ImmutableConfigurationSection configuration, HostingConfiguration model, IWebAppBuild build )
        : base( client, configuration )
    {
        Build = build;
        UseDist = model.UseDist;
    }

    /// <summary>
    /// Gets the web build of the client: its project, its output, its request path and its dev server.
    /// </summary>
    public IWebAppBuild Build { get; }

    /// <summary>
    /// Gets the name of the client.
    /// </summary>
    public string Name => Client.Name;

    /// <summary>
    /// Gets the request path under which the party serves the client ("/" for its default one).
    /// </summary>
    public string RequestPath => Build.RequestPath;

    /// <summary>
    /// Gets the port of the dev server of the client.
    /// </summary>
    public int DevServerPort => Build.DevServerPort;

    /// <summary>
    /// Gets whether the party serves the built files of the client even in Development (its "UseDist", false by default).
    /// The host's configuration overrides it for a run: "Clients:{Name}:UseDist", "Clients:UseDist".
    /// </summary>
    public bool UseDist { get; }

    /// <summary>
    /// Gets how the built files are served. Null when its "StaticFiles" option is disabled (<c>"StaticFiles": false</c>):
    /// the files are served without cache and security headers.
    /// </summary>
    public StaticFilesOption? StaticFiles => GetOption<StaticFilesOption>();

    /// <summary>
    /// Contributes the request path of the client to its description.
    /// </summary>
    /// <param name="builder">The description of the client.</param>
    protected override void ContributeDescription( ClientDescriptionBuilder builder ) => builder.RequestPath = RequestPath;

    /// <summary>
    /// Returns "Name (RequestPath)".
    /// </summary>
    /// <returns>A readable string.</returns>
    public override string ToString() => $"{Name} ({RequestPath})";
}

/// <summary>
/// The configuration model of the "Hosting" client feature (its options are next to its keys).
/// </summary>
public sealed class HostingConfiguration : IConfigurationModel
{
    /// <summary>
    /// Gets whether the party serves the built files of the client even in Development (false by default). The host's
    /// configuration overrides it for a run: "Clients:{Name}:UseDist", "Clients:UseDist".
    /// </summary>
    public bool UseDist { get; init; }
}

/// <summary>
/// Creates the "Hosting" feature of the clients that declare it.
/// </summary>
public sealed class HostingClientFeatureDriver : ClientFeatureDriver<HostingClientFeature, HostingConfiguration>
{
    /// <inheritdoc />
    protected override HostingClientFeature? Create( IActivityMonitor monitor, PartyClient client, ImmutableConfigurationSection configuration, HostingConfiguration model )
    {
        // The requirements are checked: the web build is here.
        var build = client.GetFeature<IWebAppBuild>();
        Throw.CheckState( build != null );
        return new HostingClientFeature( client, configuration, model, build );
    }
}