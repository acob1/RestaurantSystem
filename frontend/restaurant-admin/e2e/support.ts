import { APIRequestContext, Page, TestInfo, expect, request } from '@playwright/test';
const api = process.env['E2E_API']!, password = process.env['E2E_OWNER_PASSWORD']!;
export const pixel = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64');
export const unique = (info: TestInfo) => `${info.project.name}${Date.now().toString(36)}`;
const ok = async (response: Awaited<ReturnType<APIRequestContext['get']>>) => { expect(response.ok(), `${response.url()} ${await response.text()}`).toBe(true); return response.status() === 204 ? null : response.json(); };

export async function ownerApi() {
  const anonymous = await request.newContext({ baseURL: api });
  const { token } = await ok(await anonymous.post('/api/v1/auth/login', { data: { email: 'owner@example.test', password } }));
  return request.newContext({ baseURL: api, extraHTTPHeaders: { Authorization: `Bearer ${token}` } });
}
/** The same calls the automation makes when a customer writes on WhatsApp. */
export class Customer {
  private constructor(private readonly bot: APIRequestContext, readonly id: string, readonly phone: string) {}
  static async arrive() {
    const bot = await request.newContext({ baseURL: api, extraHTTPHeaders: { 'X-Restaurant-Service-Token': process.env['E2E_SERVICE_TOKEN']! } });
    const phone = '23320' + String(Math.floor(Math.random() * 1e7)).padStart(7, '0');
    return new Customer(bot, (await ok(await bot.post('/api/v1/conversations/session', { data: { whatsAppId: phone } }))).customer.id, phone);
  }
  async order(dish = 'Jollof rice with chicken', quantity = 2) {
    const menu = await ok(await this.bot.get('/api/v1/menu/items?pageSize=100'));
    const item = menu.items.find((x: { name: string }) => x.name === dish);
    await ok(await this.bot.post(`/api/v1/customers/${this.id}/cart/items`, { data: { menuItemId: item.id, quantity, instructions: 'Extra pepper' } }));
    return await ok(await this.bot.post(`/api/v1/customers/${this.id}/checkout`, { data: { fulfillment: 'Pickup' } })) as { id: string; orderNumber: string; totalMinor: number };
  }
  async payByMobileMoney(orderId: string) {
    const payment = await ok(await this.bot.post('/api/v1/payments/initialize', { data: { orderId, method: 'MoMo' } }));
    await ok(await this.bot.post('/api/v1/payments/evidence', { data: { paymentAttemptId: payment.paymentAttemptId, base64Image: pixel.toString('base64') } }));
  }
  async say(intent: string, text: string): Promise<string | null> {
    const messageId = `wamid.${Date.now()}${Math.random()}`;
    const context = await ok(await this.bot.post('/api/v1/assistant/context', { data: { whatsAppId: this.phone, messageId, text } }));
    return (await ok(await this.bot.post('/api/v1/assistant/turn', { data: { sessionId: context.sessionId, messageId, intent } }))).reply;
  }
}
export async function signIn(page: Page, email = 'owner@example.test', secret = password) {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible();
}
export async function open(page: Page, name: string) {
  const toggle = page.getByRole('button', { name: 'Toggle navigation' });
  if (await toggle.isVisible()) await toggle.click();
  await page.getByRole('navigation').getByRole('link', { name, exact: true }).click();
  await expect(page.getByRole('heading', { level: 1, name })).toBeVisible();
}
