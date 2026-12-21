import { test, expect } from '@playwright/test';
import { Customer, open, ownerApi, pixel, signIn, unique } from './support';

test.beforeAll(async () => {
  const owner = await ownerApi(), settings = await (await owner.get('/api/v1/settings')).json();
  const openingHours = settings.openingHours.map((x: { day: string }) => ({ day: x.day, opens: '00:00', closes: '00:00', closed: false }));
  expect((await owner.put('/api/v1/settings', { data: { ...settings, pickupAddress: 'Osu, Accra', openingHours } })).ok()).toBe(true);
});

test('a visitor must sign in, and returns to the page they asked for', async ({ page }) => {
  await page.goto('/customers');
  await expect(page).toHaveURL(/\/login\?returnUrl=%2Fcustomers/);
  await page.getByLabel('Email').fill('owner@example.test');
  await page.getByLabel('Password').fill('not the password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('alert')).toContainText('incorrect');
  await page.getByLabel('Password').fill(process.env['E2E_OWNER_PASSWORD']!);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Customers', exact: true })).toBeVisible();
});

test('staff create a category, add a dish with a photo and change its availability', async ({ page }, info) => {
  const id = unique(info), category = `Grill ${id}`, dish = `Kebab ${id}`;
  await signIn(page);
  await open(page, 'Menu');
  await page.getByRole('button', { name: 'Categories', exact: true }).click();
  await page.getByLabel('Name').fill(category);
  await page.getByRole('button', { name: 'Save category' }).click();
  await expect(page.getByText(`${category} saved.`)).toBeVisible();
  await expect(page.getByText(category, { exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Dishes', exact: true }).click();
  await page.getByRole('button', { name: 'Add dish' }).click();
  await page.getByLabel('Name', { exact: true }).fill(dish);
  await page.getByLabel('Category').selectOption({ label: category });
  await page.getByRole('textbox', { name: 'Price (GHS)' }).fill('free');
  await page.getByRole('button', { name: 'Save dish' }).click();
  await expect(page.getByText('Enter a price above zero')).toBeVisible();
  await page.getByRole('textbox', { name: 'Price (GHS)' }).fill('25.50');
  await page.getByRole('button', { name: 'Save dish' }).click();
  await expect(page.getByText(`${dish} saved. Choose Edit to add a photo.`)).toBeVisible();
  await page.getByRole('button', { name: `Edit ${dish}` }).click();
  await page.getByLabel('Choose a photo').setInputFiles({ name: 'kebab.png', mimeType: 'image/png', buffer: pixel });
  await page.getByRole('button', { name: 'Upload photo' }).click();
  await expect(page.getByText('Photo saved.')).toBeVisible();
  await page.getByRole('button', { name: 'Back to menu' }).click();
  await page.getByLabel('Find a dish').fill(dish);
  const row = page.getByRole('row').filter({ hasText: dish });
  await expect(row).toContainText('GHS 25.50');
  await expect(row.locator('img')).toHaveAttribute('src', /menu-images/);
  await page.getByRole('checkbox', { name: `Available: ${dish}` }).click();
  await expect(page.getByRole('checkbox', { name: `Available: ${dish}` })).not.toBeChecked();
});

test('an order is reviewed, paid, cooked and tracked by the customer', async ({ page }) => {
  const customer = await Customer.arrive(), order = await customer.order();
  await customer.payByMobileMoney(order.id);
  await signIn(page);
  await open(page, 'Orders');
  await page.getByLabel('Search').fill(order.orderNumber);
  await page.getByRole('link', { name: order.orderNumber }).click();
  await expect(page.getByRole('heading', { name: order.orderNumber })).toBeVisible();
  await expect(page.getByText('Extra pepper')).toBeVisible();
  await expect(page.locator('.grand')).toContainText('GHS 110.00');
  await expect(page.getByText('Payment under review').first()).toBeVisible();

  await open(page, 'Payment review');
  const review = page.getByRole('listitem').filter({ hasText: order.orderNumber });
  await review.getByRole('button', { name: 'Review', exact: true }).click();
  await review.getByRole('button', { name: 'View receipt' }).click();
  await expect(review.getByAltText('Payment receipt sent by the customer')).toBeVisible();
  await review.getByRole('button', { name: 'Approve' }).click();
  await expect(review.getByText('Enter the transaction reference')).toBeVisible();
  await review.getByLabel('Simulated approval').check();
  await review.getByRole('button', { name: 'Approve' }).click();
  await review.getByRole('button', { name: 'Confirm approval' }).click();
  await expect(page.getByRole('status')).toContainText(`${order.orderNumber}: payment approved`);

  await open(page, 'Kitchen');
  for (const step of ['Accept order', 'Start preparing', 'Mark ready']) await page.getByRole('button', { name: `${step} ${order.orderNumber}` }).click();
  await expect(page.getByRole('region', { name: 'Ready' })).toContainText(order.orderNumber);
  expect(await customer.say('order_status', 'Where is my order?')).toMatch(/ready/i);
  await page.getByRole('button', { name: `Mark collected ${order.orderNumber}` }).click();
  await expect(page.getByText(order.orderNumber)).toHaveCount(0);
  expect(await customer.say('order_status', 'Where is my order?')).toMatch(/complete/i);
  await page.goto(`/orders/${order.id}`);
  await expect(page.locator('.timeline')).toContainText('Test Owner');
});

test('a payment is rejected with a reason the customer can act on', async ({ page }) => {
  const customer = await Customer.arrive(), order = await customer.order('Sobolo', 1);
  await customer.payByMobileMoney(order.id);
  await signIn(page);
  await open(page, 'Payment review');
  const review = page.getByRole('listitem').filter({ hasText: order.orderNumber });
  await review.getByRole('button', { name: 'Review', exact: true }).click();
  await review.getByRole('button', { name: 'Reject' }).click();
  await expect(review.getByText('Say why the payment is rejected.')).toBeVisible();
  await review.getByLabel('Note').fill('The photo is blank');
  await review.getByRole('button', { name: 'Reject' }).click();
  await review.getByRole('button', { name: 'Confirm rejection' }).click();
  await expect(page.getByRole('status')).toContainText('payment rejected');
  await page.goto(`/orders/${order.id}`);
  await expect(page.locator('.page-heading')).toContainText('Awaiting payment');
  await expect(page.getByText('The photo is blank')).toBeVisible();
});

test('support answers a customer who asked for a person', async ({ page }) => {
  const customer = await Customer.arrive();
  await customer.say('handoff', 'I want to talk to a person');
  await signIn(page);
  await open(page, 'Waiting for staff');
  await page.getByRole('button', { name: customer.phone }).click();
  await page.getByLabel('Your reply').fill('Hello, how can I help?');
  await page.getByRole('button', { name: 'Send reply' }).click();
  await expect(page.locator('.chat')).toContainText('Hello, how can I help?');
  expect(await customer.say('menu', 'menu')).toBeNull();
  await page.getByRole('button', { name: 'Hand back to assistant' }).click();
  await expect(page.getByRole('button', { name: customer.phone })).toHaveCount(0);
  expect(await customer.say('menu', 'menu')).toContain('GHS');
});

test('kitchen staff see only their own work', async ({ page }, info) => {
  const email = `${unique(info)}@example.test`, secret = 'a-long-kitchen-passphrase';
  expect((await (await ownerApi()).post('/api/v1/staff', { data: { email, displayName: 'Kofi Kitchen', password: secret, roles: ['Kitchen'] } })).ok()).toBe(true);
  await signIn(page, email, secret);
  await expect(page.getByText('Verified revenue')).toHaveCount(0);
  await open(page, 'Kitchen');
  await expect(page.getByRole('navigation').getByText('Payment review')).toHaveCount(0);
  await page.goto('/payments');
  await expect(page.getByRole('heading', { name: 'No access' })).toBeVisible();
});

test('every page fits the screen without errors, and signing out ends the session', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('console', message => { if (message.type() === 'error') errors.push(`${message.text()} ${message.location().url}`); });
  await signIn(page);
  for (const name of ['Orders', 'Kitchen', 'Payment review', 'Waiting for staff', 'Customers', 'Menu', 'Reports', 'Failed events', 'Settings', 'Staff', 'Audit log', 'Overview']) {
    await open(page, name);
    await expect(page.locator('.skeleton')).toHaveCount(0);
    // Phones widen the layout to fit overflow, so compare with the device width rather than window.innerWidth.
    expect(await page.evaluate(() => document.documentElement.scrollWidth), `${name} is wider than the screen`).toBeLessThanOrEqual(page.viewportSize()!.width);
  }
  expect(errors).toEqual([]);
  const token = await page.evaluate(() => JSON.parse(sessionStorage.getItem('restaurant.session')!).token);
  const toggle = page.getByRole('button', { name: 'Toggle navigation' });
  if (await toggle.isVisible()) await toggle.click();
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible();
  expect((await page.request.get('/api/v1/auth/me', { headers: { Authorization: `Bearer ${token}` } })).status()).toBe(401);
  await page.goto('/orders');
  await expect(page).toHaveURL(/login/);
});
