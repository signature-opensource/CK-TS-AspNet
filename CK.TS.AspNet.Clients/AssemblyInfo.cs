using CK.Core;

// The "Clients" section of the host's configuration, read by MapClients: "Clients:UseDist" and "Clients:{Name}:UseDist"
// override the "UseDist" of the client applications for a run. No model: a key per client application and a scalar in
// the same section.
[assembly: ConfigurationHostSection( "Clients" )]
