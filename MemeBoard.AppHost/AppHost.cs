var builder = DistributedApplication.CreateBuilder(args);

var rustfs = builder.AddRustFs("rustfs")
    .WithDataVolume();

var rustfsBucketInitializer = builder.AddDotnetProject("rustfs-bucket-initializer", "../MemeBoard/MemeBoard.csproj")
    .WithEnvironment("MEMEBOARD_RUSTFS_BUCKET_INIT", "true")
    .WithReference(rustfs)
    .WaitFor(rustfs);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("MemeBoardPlatform_PostgresData")
    .WithPgAdmin();

var memeboardDB = postgres.AddDatabase("MemeBoarddb");

var keycloak = builder.AddKeycloak("keycloak", port: 8080)
    .WithDataVolume()
    .WithRealmImport("Keycloak/realm-memehub.json");

var api = builder.AddDotnetProject("api", "../MemeBoard/MemeBoard.csproj")
    .WithReference(memeboardDB)
    .WaitFor(memeboardDB)
    .WithReference(rustfs).WaitFor(rustfs)
    .WithReference(keycloak)
    .WaitFor(keycloak)
    .WithEnvironment("Keycloak__Url", keycloak.GetEndpoint("http"))
    .WaitForCompletion(rustfsBucketInitializer);

builder.AddNpmApp("frontend", "../memeboard_frontend", "dev")
    .WithHttpEndpoint(port: 5173, env: "PORT")
    .WithEnvironment("VITE_API_PROXY_TARGET", api.GetEndpoint("https"))
    .WithEnvironment("VITE_KEYCLOAK_URL", keycloak.GetEndpoint("http"))
    .WithReference(api)
    .WithReference(keycloak)
    .WaitFor(api)
    .WaitFor(keycloak)
    .WithExternalHttpEndpoints();

builder.Build().Run();
