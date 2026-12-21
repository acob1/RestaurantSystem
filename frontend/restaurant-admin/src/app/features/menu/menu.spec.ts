import { HttpEventType } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { API, configure, page, render } from '../../testing';
import { MenuItem } from '../../shared/models/models';
import { ItemForm } from './item-form';
import { Categories } from './categories';
import { Menu } from './menu';
const item = (more: Partial<MenuItem> = {}): MenuItem => ({ id: 'm1', categoryId: 'mains', name: 'Jollof rice', description: 'Freshly made', priceMinor: 4550, available: true, allergens: null, preparationMinutes: 20, imageUrl: null,
  variants: [{ id: 'v1', name: 'Large', priceMinor: 6000, available: true }], addons: [], stockQuantity: null, ...more });
const categories = [{ id: 'mains', name: 'Mains', sortOrder: 0 }];
const photo = (size = 10, type = 'image/png') => { const file = new File(['x'], 'dish.png', { type }); Object.defineProperty(file, 'size', { value: size }); return file; };

describe('Menu', () => {
  let http: HttpTestingController;
  const load = (items: MenuItem[]) => { http.expectOne(`${API}/menu/manage/items?page=1&pageSize=100`).flush(page(items)); http.expectOne(`${API}/menu/categories`).flush(categories); };
  it('shows exact prices and filters without changing server data', async () => {
    http = configure(['Manager']); const view = await render(Menu);
    expect(view.element.querySelector('.skeleton')).not.toBeNull();
    load([item()]); view.update();
    expect(view.text()).toContain('GHS 45.50'); expect(view.text()).toContain('Sizes: Large');
    view.type('[type=search]', 'missing');
    expect(view.text()).toContain('No dishes match your search');
  });
  it('returns to the list after saving a dish and says so', async () => {
    http = configure(['Manager']); const view = await render(Menu);
    load([item({ imageUrl: 'https://res.cloudinary.com/demo/image/upload/m1.jpg' })]); view.update(); view.click('Edit Jollof rice');
    expect(view.text()).toContain('Edit dish'); view.click('Save dish');
    http.expectOne(`${API}/menu/items/m1`).flush(item({ imageUrl: 'https://res.cloudinary.com/demo/image/upload/m1.jpg' }));
    load([item()]); view.update();
    expect(view.text()).not.toContain('Edit dish'); expect(view.text()).toContain('Jollof rice saved.'); expect(view.text()).not.toContain('Choose Edit');
  });
  it('switches availability with a checkbox', async () => {
    http = configure(['Kitchen']); const view = await render(Menu);
    const box = (name: string) => view.element.querySelector<HTMLInputElement>(`input[aria-label="Available: ${name}"]`)!;
    load([item(), item({ id: 'm2', name: 'Waakye' })]); view.update();
    expect(box('Jollof rice').checked).toBe(true); box('Jollof rice').click(); view.update();
    expect(box('Jollof rice').closest('label')!.getAttribute('aria-busy')).toBe('true'); expect(box('Waakye').closest('label')!.getAttribute('aria-busy')).toBeNull(); expect(box('Waakye').disabled).toBe(true);
    const request = http.expectOne(`${API}/menu/items/m1/availability`);
    expect([request.request.method, request.request.body]).toEqual(['PATCH', { available: false }]);
    request.flush(item({ available: false })); load([item({ available: false })]); view.update();
    expect(box('Jollof rice').checked).toBe(false);
  });
  it('leaves the checkbox as it was when the change fails', async () => {
    http = configure(['Kitchen']); const view = await render(Menu); load([item()]); view.update();
    const box = view.element.querySelector<HTMLInputElement>('input[aria-label="Available: Jollof rice"]')!; box.click(); view.update();
    http.expectOne(`${API}/menu/items/m1/availability`).error(new ProgressEvent('offline')); view.update();
    expect(box.checked).toBe(true); expect(view.element.querySelector('[role=alert]')).not.toBeNull();
  });
  it('hides editing from kitchen staff', async () => {
    http = configure(['Kitchen']); const view = await render(Menu); load([item()]); view.update();
    expect(view.button('Edit')).toBeUndefined(); expect(view.button('Add dish')).toBeUndefined(); expect(view.button('Categories')).toBeUndefined();
  });
  it('offers a retry when loading fails', async () => {
    http = configure(['Manager']); const view = await render(Menu);
    http.expectOne(`${API}/menu/categories`); http.expectOne(`${API}/menu/manage/items?page=1&pageSize=100`).error(new ProgressEvent('offline')); view.update();
    expect(view.element.querySelector('[role=alert]')!.textContent).toContain('could not be reached');
    view.click('Try again'); load([]); view.update();
    expect(view.text()).toContain('Your menu is empty');
  });
});

describe('ItemForm', () => {
  let http: HttpTestingController;
  beforeEach(() => { http = configure(['Manager']); URL.createObjectURL = vi.fn(() => 'blob:preview'); URL.revokeObjectURL = vi.fn(); });
  it.each(['', '0', '-5', '4.555', 'free'])('refuses the price "%s"', async price => {
    const view = await render(ItemForm, { item: null, categories });
    view.type('[formcontrolname=name]', 'Waakye'); view.type('[formcontrolname=price]', price); view.click('Save dish');
    expect(view.text()).toContain('Enter a price above zero'); http.expectNone(() => true);
  });
  it('adds a dish with sizes, in pesewas', async () => {
    const view = await render(ItemForm, { item: null, categories });
    view.type('[formcontrolname=name]', ' Waakye '); view.type('[formcontrolname=price]', '45.5'); view.click('Add size');
    view.click('Save dish'); expect(view.text()).toContain('Enter a name and a price');
    view.type('.option [formcontrolname=name]', 'Small'); view.type('.option [formcontrolname=price]', '30'); view.click('Save dish');
    const request = http.expectOne(`${API}/menu/items`);
    expect(request.request.body).toMatchObject({ name: 'Waakye', categoryId: 'mains', priceMinor: 4550, stockQuantity: null, variants: [{ id: null, name: 'Small', priceMinor: 3000, available: true }], addons: [] });
    const closed: (string | null)[] = []; (view.page as ItemForm).closed.subscribe(x => closed.push(x));
    request.flush(item()); view.update(); expect(closed).toEqual(['Jollof rice saved. Choose Edit to add a photo.']);
  });
  it('edits keep option ids so past choices stay linked', async () => {
    const view = await render(ItemForm, { item: item(), categories });
    view.click('Save dish'); const request = http.expectOne(`${API}/menu/items/m1`);
    expect(request.request.method).toBe('PUT'); expect(request.request.body.variants[0].id).toBe('v1');
  });
  it('previews a photo, reports progress and shows the stored image', async () => {
    const view = await render(ItemForm, { item: item(), categories });
    view.page.choose({ target: { files: [photo()] } } as unknown as Event); view.update();
    expect(view.element.querySelector<HTMLImageElement>('.photo')!.src).toBe('blob:preview');
    view.click('Upload photo'); const request = http.expectOne(`${API}/menu/items/m1/image`);
    expect((request.request.body as FormData).get('file')).toBeInstanceOf(File);
    request.event({ type: HttpEventType.UploadProgress, loaded: 5, total: 10 }); view.update();
    expect(view.element.querySelector('progress')!.value).toBe(50);
    request.flush(item({ imageUrl: 'https://images.example/dish.png' })); view.update();
    expect(view.element.querySelector<HTMLImageElement>('.photo')!.src).toBe('https://images.example/dish.png'); expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:preview');
  });
  it('explains rejected photos', async () => {
    const view = await render(ItemForm, { item: item(), categories });
    const choose = (file: File) => { view.page.choose({ target: { files: [file] } } as unknown as Event); view.update(); };
    choose(photo(6 * 1024 * 1024)); expect(view.text()).toContain('larger than 5 MB');
    choose(photo(10, 'image/svg+xml')); expect(view.text()).toContain('Choose a JPEG, PNG or WebP'); expect(view.button('Upload photo')).toBeUndefined();
    choose(photo()); view.click('Upload photo');
    http.expectOne(`${API}/menu/items/m1/image`).flush({ error: 'Image storage rejected the upload.' }, { status: 400, statusText: 'Bad Request' }); view.update();
    expect(view.text()).toContain('Image storage rejected the upload.'); expect(view.button('Upload photo')!.disabled).toBe(false);
  });
});

describe('Categories', () => {
  let http: HttpTestingController;
  beforeEach(() => { http = configure(['Manager']); });
  it('shows that a save is running, then confirms it', async () => {
    const view = await render(Categories);
    http.expectOne(`${API}/menu/categories`).flush([]); view.update();
    view.type('[formcontrolname=name]', ' Rice Dishes '); view.click('Save category'); view.update();
    expect(view.text()).toContain('Saving…');
    expect(view.button('Saving…')?.getAttribute('aria-busy')).toBe('true');
    const request = http.expectOne(r => r.method === 'POST' && r.url === `${API}/menu/categories`);
    expect(request.request.body).toMatchObject({ name: 'Rice Dishes' });
    request.flush({ id: 'c1', name: 'Rice Dishes', sortOrder: 0 }); view.update();
    http.expectOne(`${API}/menu/categories`).flush([{ id: 'c1', name: 'Rice Dishes', sortOrder: 0 }]); view.update();
    expect(view.text()).toContain('Rice Dishes saved.'); expect(view.text()).toContain('Save category'); expect(view.button('Save category')?.hasAttribute('aria-busy')).toBe(false);
  });
});
