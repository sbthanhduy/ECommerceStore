// Visitors who browse the shop and fill their cart. Run with k6 (https://k6.io):
//   k6 run -e BASE_URL=http://localhost:5000 -e VISITORS=100 tests/load/shop.js
// Never run it against a shop with real customers, and not against a server that isn't yours.
import http from 'k6/http';
import { check, sleep } from 'k6';

const base = __ENV.BASE_URL || 'http://localhost:5000';
const visitors = Number(__ENV.VISITORS || 100);
const json = { headers: { 'Content-Type': 'application/json' } };

export const options = {
  stages: [
    { duration: '10s', target: visitors },
    { duration: '30s', target: visitors },
    { duration: '5s', target: 0 },
  ],
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500'],
    checks: ['rate>0.99'],
  },
};

const pick = (list) => list[Math.floor(Math.random() * list.length)];

export default function () {
  const sort = pick(['name', 'priceAsc', 'priceDesc']);
  const list = http.get(`${base}/api/products?sort=${sort}&pageIndex=${pick([1, 2, 3])}&pageSize=10`,
    { tags: { name: 'list' } });
  if (!check(list, { 'list has products': (r) => r.status === 200 && r.json('data').length > 0 })) return;
  sleep(1);

  const product = pick(list.json('data'));
  const [details, reviews] = http.batch([
    ['GET', `${base}/api/products/${product.id}`, null, { tags: { name: 'product' } }],
    ['GET', `${base}/api/products/${product.id}/reviews`, null, { tags: { name: 'reviews' } }],
  ]);
  check(details, { 'product found': (r) => r.status === 200 });
  check(reviews, { 'reviews found': (r) => r.status === 200 });
  sleep(1);

  const id = `load-${__VU}`;
  const cart = http.post(`${base}/api/cart`, JSON.stringify({
    id,
    items: [{
      productId: product.id, productName: product.name, price: product.price, quantity: 1,
      pictureUrl: product.pictureUrl, brand: product.brand, type: product.type,
    }],
  }), { ...json, tags: { name: 'save cart' } });
  check(cart, { 'cart saved': (r) => r.status === 200 });

  // Often another copy of the API answers this one
  const saved = http.get(`${base}/api/cart?id=${id}`, { tags: { name: 'read cart' } });
  check(saved, { 'cart is the same': (r) => r.status === 200 && r.json('items.0.productId') === product.id });
  sleep(1);
}
