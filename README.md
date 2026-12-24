# SimpleMarketplace

SimpleMarketplace is a Blazor Server marketplace where one account can buy and sell. Buyers can browse and filter listings, maintain a persistent cart, place orders, review ordered products, and see purchase history. Sellers can manage their own listings and stock, upload product images, and track fulfillment and sales. Administrators can manage users, products, and categories.

See [the business requirements](docs/01-business-requirements.md) for the full marketplace scope, inventory rules, security constraints, and unresolved product decisions.

## Run locally

1. Set `ConnectionStrings__DefaultConnection` to a SQL Server connection string.
2. Run `dotnet run` from the project directory. Startup applies pending EF Core migrations.
3. Open the local URL printed by the app.

Product images are stored locally under `wwwroot/uploads/product-images`. The initial upload limit is 5 MB and accepts JPG, PNG, and WebP files.

In local development, registration displays a local email confirmation link. In other environments, configure `Email__SmtpHost`, `Email__From`, and optionally `Email__SmtpPort`, `Email__EnableSsl`, `Email__Username`, and `Email__Password` so registration can deliver confirmation messages. Accounts cannot sign in until their email is confirmed.

Seller inventory exports are available from the dashboard and sales page. Administrators can export marketplace-wide inventory and stock movement history from the admin dashboard. CSV and XLSX formats are supported.

## Configure an administrator

Set these environment variables before starting the app:

```powershell
$env:AdminSeed__Email = "admin@example.com"
$env:AdminSeed__Password = "Use-A-Strong-Password1!"
dotnet run
```

At startup, the app creates the `Admin` role if needed, creates the configured user if it does not exist, and assigns that user the role. Keep the password in environment configuration or a secret store, not in source control. Clear these variables after the first startup if you do not want startup to maintain the configured admin assignment.

## Tests

Run the test project with:

```powershell
dotnet test Tests/SimpleMarketplace.Tests.csproj
```
