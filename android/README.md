# Skinet for Android

The customer app of the shop, written in Kotlin with Jetpack Compose. It uses the same API as the website. Managing products and orders is only possible on the website.

## Run it on the emulator

1. Start the API as described in the [main README](../README.md). It must answer on http://localhost:5000.
2. Open the `android` folder in Android Studio and press Run.

On the command line, `./gradlew installDebug` does the same. The Android SDK and Java 17, 21 or 25 are needed.

The emulator reaches your computer as `10.0.2.2`, which is the default address in debug builds. For another address, for example to use a real phone:

```bash
./gradlew installDebug -PshopApiUrl=http://192.168.1.10:5000/
```

The API must then also listen on that address: `dotnet run --urls http://0.0.0.0:5000`.

Payments need the Stripe webhook from the main README. Without it an order stays on "Waiting for payment". The publishable key in the app and the secret key of the API must belong to the same Stripe account.

## Tests

```bash
./gradlew testDebugUnitTest
```

## Release build

Put these in `~/.gradle/gradle.properties`, never in this project:

| Setting | Meaning |
| --- | --- |
| `shopApiUrl` | Address of the API, must start with `https://` and end with `/` |
| `shopStripeKey` | Stripe publishable key (`pk_live_...`) |
| `shopKeystore` | Path of the keystore that signs the app |
| `shopKeystorePassword`, `shopKeyAlias`, `shopKeyPassword` | Access to that keystore |

Then run `./gradlew bundleRelease` and upload `app/build/outputs/bundle/release/app-release.aab` to the Play Console. Raise `versionCode` in `app/build.gradle.kts` for every upload.

Keep a backup of the keystore. The `applicationId` (`com.skinet.shop`) can't be changed after the first upload.

## How it is organised

- `data`: the API, login, cart and prices. Totals are calculated in the app only to show them. The server decides what is paid.
- `ui`: one file per screen or group of screens, `Navigation.kt` connects them.
- `ShopApp.kt`: creates the objects that live as long as the app.
