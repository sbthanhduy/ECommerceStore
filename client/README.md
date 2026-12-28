# Website of the shop

Angular 22 with Angular Material and Tailwind CSS. How to install and start everything is in the [main README](../README.md).

| Command | What it does |
| --- | --- |
| `npm start` | Development server on https://localhost:4200, reloads after every change. Needs the API on https://localhost:5001 |
| `npm run build` | Production build into `../API/wwwroot`, where the API serves it |
| `npx ng generate component features/name` | Creates a new component |

There are no automated tests for the website yet.

## How it is organised

- `src/app/core`: services, route guards and HTTP interceptors
- `src/app/features`: one folder per part of the shop, such as `cart`, `checkout` and `admin`
- `src/app/layout`: the header with the search field, and the footer
- `src/app/shared`: components, pipes and models used in several places
- `src/environments`: address of the API and the Stripe publishable key
- `src/styles.scss` and `tailwind.config.js`: colours, font and corners, also for Angular Material
