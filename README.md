# E-commerce app

An e-commerce store using .NET 8 and Angular 18, Self-guided project based on modern e-commerce practices.

# Running the project

To run this project locally you will need to have installed:

1. Docker
2. .Net SDK v8
3. NodeJS (at least version 20.11.1) - Optional if you want to run the Angular app separately in development mode
4. Clone the project in a User folder on your computer by running:

5. Restore the packages by running:

```bash
# From the solution folder (skinet-2024)
dotnet restore

# Change directory to client to run the npm install.  Only necessary if you want to run
# the angular app in development mode using the angular dev server
cd client
npm install
```

6. Most of the functionality will work without Stripe or OpenAI. To use payments and semantic search, store your own keys as user secrets, which keeps them out of git:

```bash
cd API
dotnet user-secrets set "StripeSettings:SecretKey" "sk_test_REPLACEME"
dotnet user-secrets set "StripeSettings:WhSecret" "whsec_REPLACEME"
dotnet user-secrets set "OpenAi:ChatCompletionApiKey" "REPLACEME"
dotnet user-secrets set "OpenAi:TextEmbeddingApiKey" "REPLACEME"
```

The matching Stripe publishable key goes in `client/src/environments`. In development an admin account is created from `AdminUser` in `appsettings.Development.json`. In production, set `AdminUser__Email`, `AdminUser__Password` and `Cors__AllowedOrigins__0` as environment variables, plus the email settings: `Email__SmtpHost`, `Email__SmtpPort`, `Email__Username`, `Email__Password`, `Email__From` and `Email__ClientUrl` (the public address of the shop). Behind a reverse proxy or load balancer also set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, otherwise all visitors share one rate limit.

`docker compose up --build` runs everything, including the client, on http://localhost:5000. For monitoring, `/health/live` tells whether the app runs and `/health/ready` whether it can reach the database and Redis.

## Several servers

`docker compose -f compose.yaml -f compose.scale.yaml up --build -d` runs three copies of the API behind an nginx load balancer on http://localhost:5000. Add `--scale api=5` for another number, then run `docker compose -f compose.yaml -f compose.scale.yaml restart loadbalancer`. It is an example for your own hosting, with development passwords and without HTTPS. When you host several copies yourself:

- Run `dotnet API.dll --migrate` once before every new version. It updates the database and stops. Set `Database__MigrateOnStart=false` on the copies, so they don't all try it at the same time.
- All copies need the same database and Redis. Carts, cached pages and live notifications are shared through Redis.
- The load balancer must allow WebSockets. Customers don't have to stay on the same copy.
- Set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, and make sure the copies can only be reached through the load balancer.
- Every copy counts rate limits on its own. `RateLimits__SensitivePerMinute` (20, for logins and vouchers) and `RateLimits__AiPerMinute` (15) are per visitor address. Mobile customers often share one, so consider a higher limit for logins during a big sale. An account is locked for a few minutes after several wrong passwords anyway.
- If you create the SQL Server database by hand, switch on `READ_COMMITTED_SNAPSHOT`. Otherwise product pages wait for orders that are being saved. It is already on when the app creates the database, and by default in Azure SQL.

`tests/load/shop.js` is a load test for [k6](https://k6.io). Only run it against a test server.

## Development notes

Emails are caught by Mailpit during development, read them on http://localhost:8025.

Items are reserved when a customer places the order, and return to stock when it isn't paid within `Checkout:ReservationMinutes` (15 by default). So during a sale nobody can pay for an item that is already gone. The product pages are cached for 30 seconds and can show old stock for that long.

Admins put a product on sale with the tag button in the admin catalogue or with "Manage sale" on the product page: a sale price per size or colour, a start and end time, and optionally a limit per customer. The Sales tab lists all sales. Prices change by themselves at the start and end, on the product pages up to 30 seconds later. The limit counts everything a logged-in customer ordered since the sale started, except cancelled and refunded orders.

Tax is set per country in the `Tax` section of `API/appsettings.json`. The shop only delivers to the countries listed there, currently Vietnam. Each rate has a start date, so a new rate can be added before it takes effect. `PricesIncludeTax` says whether product prices already contain the tax (`true`) or it is added at checkout (`false`).

Run the tests with `dotnet test`. The Android app is described in [android/README.md](android/README.md).

7. To use the Stripe webhook you will also need to use the StripeCLI, and when you run this you will be given a whsec key which you will need to add to the user secrets (see step 6).   To get this key and instructions on how to install the Stripe CLI you can go to your Stripe dashboad ⇒ Developers ⇒ Webhooks ⇒ Add local listener.   The whsec key will be visible in the terminal when you run Stripe.
8. Once you have the Stripe CLI you can then run this so it listens to stripe events and forward them to the .Net API:

```bash
#login to stripe
stripe login

# listen to stripe events and forward them to the API
stripe listen --forward-to https://localhost:5001/api/payments/webhook -e payment_intent.succeeded,payment_intent.payment_failed
```

9. The app uses both Sql Server and Redis.   To start these services then you need to run this command from the solution folder.  These are both configured to run on their default ports so ensure you do not have a conflicting DB server running on either port 1433 or port 6379 on your computer:

```bash
# in the skinet-2024 folder (root directory of the app)
docker compose up -d sql redis redis_vector mailpit
```

10. You can then run the app and browse to it locally by running:

```bash
# run this from the API folder
cd API
dotnet run
```

11. The API serves the Angular app from `API/wwwroot`, which is not in git. Build it once with `npm run build` in the client folder, then browse to https://localhost:5001. You can also skip this and use the Angular dev server (next steps).
12. If you wish to run the Angular app in development mode you will need to install a self signed SSL certificate.  The client app is using an SSL certificate generated by mkcert.   To allow this to work on your computer you will need to first install mkcert using the instructions provided in its repo [here](https://github.com/FiloSottile/mkcert), then run the following command:

```bash
# cd into the client ssl folder
cd client/ssl
mkcert localhost
```

13. You can then run both the .Net app and the client app.

```bash
# terminal tab 1
cd API
dotnet run

# terminal tab 2
ng serve
```

14. Then browse to [https://localhost:4200](https://localhost:4200) 
15. You can use the Stripe test cards available from [here](https://docs.stripe.com/testing#cards) to pay for the orders.
