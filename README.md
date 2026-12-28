# E-commerce app

An online shop with a .NET 10 API, an Angular 22 website and a native Android app.

**Customers** can search and filter products, look at pictures and videos, choose sizes and colours, use voucher codes, pay with Stripe, follow and cancel orders, write reviews and keep a wishlist. An AI search finds products by meaning instead of exact words.

**Admins** can manage products, their pictures and videos, stock and sales, ship orders, and refund all or part of a payment.

| Folder | Content |
| --- | --- |
| `API` | Web API, also serves the built website |
| `Core` | Entities and interfaces |
| `Infrastructure` | Database, payments, emails, stock and other services |
| `client` | Angular website |
| `android` | Android app, see [android/README.md](android/README.md) |
| `tests` | API tests and a load test |
| `deploy` | nginx settings for several copies of the API |

## Quick start with Docker

You only need Docker:

```bash
git clone https://github.com/sbthanhduy/ECommerceStore.git
cd ECommerceStore
docker compose up --build
```

| Address | What it is |
| --- | --- |
| http://localhost:5000 | The shop |
| http://localhost:8025 | All emails the shop sends (Mailpit catches them, nothing is delivered) |

The first start creates the database with example products and an admin account. Its email and password are under `AdminUser` in `API/appsettings.Development.json`.

Browsing works without any keys. For payments, AI features and uploads, put your own in a file called `.env` next to `compose.yaml`. Git ignores it:

```bash
STRIPE_SECRET_KEY=sk_test_...
STRIPE_WEBHOOK_SECRET=whsec_...
OPENAI_API_KEY=sk-...

# Only for uploading product pictures and videos
CLOUDINARY_CLOUD_NAME=...
CLOUDINARY_API_KEY=...
CLOUDINARY_API_SECRET=...
```

Payments need two more things, see [Stripe](#stripe).

## Development

### What you need

- Docker, for SQL Server, Redis and Mailpit
- .NET SDK 10
- Node.js 24.15 or newer

### First time

```bash
# Download the packages
dotnet restore
cd client
npm install
cd ..

# Trust the development certificate of the API (https://localhost:5001)
dotnet dev-certs https --trust
```

The Angular development server uses a certificate made with [mkcert](https://github.com/FiloSottile/mkcert). Install mkcert, then create your own:

```bash
mkcert -install
cd client/ssl
mkcert localhost
```

`npm start` needs these files. Git ignores them, so everyone has their own.

Store your keys as user secrets, which keeps them out of git:

```bash
cd API
dotnet user-secrets set "StripeSettings:SecretKey" "sk_test_..."
dotnet user-secrets set "StripeSettings:WhSecret" "whsec_..."
dotnet user-secrets set "OpenAi:ChatCompletionApiKey" "sk-..."
dotnet user-secrets set "OpenAi:TextEmbeddingApiKey" "sk-..."

# Only for uploading product pictures and videos
dotnet user-secrets set "CloudinarySettings:CloudName" "..."
dotnet user-secrets set "CloudinarySettings:ApiKey" "..."
dotnet user-secrets set "CloudinarySettings:ApiSecret" "..."
```

### Every time

```bash
# From the main folder: start the databases and the mail catcher.
# Ports 1433, 6379 and 6380 must be free.
docker compose up -d sql redis redis_vector mailpit

# Terminal 1: the API on https://localhost:5001
cd API
dotnet run

# Terminal 2: the website on https://localhost:4200
cd client
npm start
```

The API can also serve the website itself. Run `npm run build` in `client`, then open https://localhost:5001. The result goes to `API/wwwroot`, which is not in git.

### Stripe

1. Put your publishable key (`pk_test_...`) in `client/src/environments`: `environment.development.ts` is used by `npm start`, `environment.ts` by Docker and `npm run build`. It must belong to the same Stripe account as the secret key.
2. Install the [Stripe CLI](https://docs.stripe.com/stripe-cli) and let it pass payment events to the API. Without it, orders stay unpaid:

```bash
stripe login
stripe listen --forward-to https://localhost:5001/api/payments/webhook -e payment_intent.succeeded,payment_intent.payment_failed
```

With Docker, forward to `http://localhost:5000/api/payments/webhook` instead. The command prints the `whsec_...` key for the settings above. Restart the API after changing it.

Pay with a [Stripe test card](https://docs.stripe.com/testing#cards), for example `4242 4242 4242 4242`.

### Tests

```bash
dotnet test
```

A few tests need a real SQL Server or Redis and are skipped without them. GitHub runs them on every push. To run them yourself, set `TEST_SQLSERVER` to a connection string, `TEST_REDIS` to a Redis address and `TEST_REDIS_SEARCH` to the address of a Redis with search. Use test servers, not ones with data you need.

`tests/load/shop.js` is a load test for [k6](https://k6.io). Only run it against a test server.

### Database changes

After changing an entity, create a migration from the main folder. The API applies it at the next start.

```bash
dotnet tool install --global dotnet-ef --version "10.*"
dotnet ef migrations add NameOfTheChange -p Infrastructure -s API
```

## Name, logo and home page

The shop still has a placeholder as its name and logo. To replace them, change:

| Where | What |
| --- | --- |
| `client/src/app/shared/shop-name.ts` | Name in the header and footer |
| `client/src/index.html` | Title of the browser tab |
| `client/public/images/logo.svg`, `client/public/favicon.ico` | Logo and browser icon |
| `Email:StoreName` in `API/appsettings.json` | Name in emails, for example `"Email": { "StoreName": "My shop" }` |
| `client/public/images/hero.webp`, `client/src/app/features/home/home.component.html` | Picture, title and text at the top of the home page |
| `android/app/src/main/res/values/strings.xml` | Name of the Android app |

The rest of the home page follows the catalogue: the six categories with the most products, four products that are on sale, and the four newest ones.

## How the shop works

**Search:** the search field looks for the text in the name, brand and category of a product. When nothing matches, or when the customer chooses "Show similar products", the AI search looks for the closest matches by meaning. Without the AI service, only that part is missing.

**Pictures and videos:** admins add them in the product form: JPG, PNG or WebP pictures up to 10 MB, MP4 videos up to 40 MB, or links to YouTube videos. Each one can have a description and be shown for one colour only. The first picture is also used in the shop, the cart and orders. Cloudinary stores the files, makes the size that each screen needs, and prepares a new video in the background, so it may not play for the first few minutes. Files that are no longer used are deleted there after a day, except pictures that are part of an order. The limits are in `Infrastructure/Helpers/MediaFile.cs`.

**Stock:** items are reserved when the customer places the order, and return to stock when it isn't paid within `Checkout:ReservationMinutes` (15 by default). So during a sale nobody can pay for an item that is already gone. The product pages are cached for 30 seconds and can show old stock for that long.

**Sales:** admins put a product on sale with the tag button in the admin catalogue or with "Manage sale" on the product page: a sale price per size or colour, a start and end time, and optionally a limit per customer. The Sales tab lists all sales. Prices change by themselves at the start and end, on the product pages up to 30 seconds later. The limit counts everything a logged-in customer ordered since the sale started, except cancelled and refunded orders.

**Tax:** rates are set per country in the `Tax` section of `API/appsettings.json`. The shop only delivers to the countries listed there, currently Vietnam. Each rate has a start date, so a new rate can be added before it takes effect. `PricesIncludeTax` says whether product prices already contain the tax (`true`) or it is added at checkout (`false`).

## Production

`compose.yaml` is for development only: it has a known database password and no HTTPS. For a real shop, build the image with `docker build -f API/Dockerfile -t ecommerce-store .` and set these environment variables. Put your live Stripe publishable key in `client/src/environments/environment.ts` before building.

| Variable | Meaning |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | SQL Server |
| `ConnectionStrings__Redis` | Redis for carts, cached pages and live notifications |
| `ConnectionStrings__RedisVector` | Redis with search, for the AI search |
| `StripeSettings__SecretKey`, `StripeSettings__WhSecret` | Stripe secret key and webhook key |
| `OpenAi__Endpoint`, `OpenAi__ChatCompletionModelId`, `OpenAi__TextEmbeddingModelId`, `OpenAi__ChatCompletionApiKey`, `OpenAi__TextEmbeddingApiKey` | AI service. The API doesn't start without this section, see `appsettings.Development.json` for an example |
| `CloudinarySettings__CloudName`, `CloudinarySettings__ApiKey`, `CloudinarySettings__ApiSecret` | Storage for uploaded product pictures and videos. Without them the shop works, but uploads fail |
| `Email__SmtpHost`, `Email__SmtpPort`, `Email__Username`, `Email__Password`, `Email__From` | Mail server. No emails are sent without a host |
| `Email__ClientUrl` | Public address of the shop, used for links in emails |
| `AdminUser__Email`, `AdminUser__Password` | Admin account, created at the first start |
| `Cors__AllowedOrigins__0` | Public address of the shop |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` behind a reverse proxy or load balancer. Otherwise all visitors share one rate limit |

In the Stripe dashboard, add a webhook to `https://<your shop>/api/payments/webhook` with the events `payment_intent.succeeded` and `payment_intent.payment_failed`.

Back up the database before every new version, because the start updates it. For monitoring, `/health/live` tells whether the app runs and `/health/ready` whether it can reach the database and Redis.

### Several servers

```bash
docker compose -f compose.yaml -f compose.scale.yaml up --build -d
```

This runs three copies of the API behind an nginx load balancer on http://localhost:5000. Add `--scale api=5` for another number, then run `docker compose -f compose.yaml -f compose.scale.yaml restart loadbalancer`. It is an example for your own hosting, with development passwords and without HTTPS. When you host several copies yourself:

- Run `dotnet API.dll --migrate` once before every new version. It updates the database and stops. Set `Database__MigrateOnStart=false` on the copies, so they don't all try it at the same time.
- All copies need the same database and Redis. Carts, cached pages and live notifications are shared through Redis.
- The load balancer must allow WebSockets, and requests of 45 MB for video uploads. Customers don't have to stay on the same copy.
- Set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, and make sure the copies can only be reached through the load balancer.
- Every copy counts rate limits on its own. `RateLimits__SensitivePerMinute` (20, for logins and vouchers) and `RateLimits__AiPerMinute` (15) are per visitor address. Mobile customers often share one, so consider a higher limit for logins during a big sale. An account is locked for a few minutes after several wrong passwords anyway.
- If you create the SQL Server database by hand, switch on `READ_COMMITTED_SNAPSHOT`. Otherwise product pages wait for orders that are being saved. It is already on when the app creates the database, and by default in Azure SQL.
