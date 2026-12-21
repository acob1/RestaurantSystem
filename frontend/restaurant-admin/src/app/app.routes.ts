import { Routes } from '@angular/router';
import { allowed, signedIn, signedOut } from './core/guards/guards';
export const routes: Routes = [
  { path: 'login', title: 'Sign in · Accra Kitchen', canActivate: [signedOut], loadComponent: () => import('./features/auth/login').then(m => m.Login) },
  { path: '', canActivate: [signedIn], loadComponent: () => import('./layouts/shell').then(m => m.Shell), children: [
    { path: '', pathMatch: 'full', title: 'Overview · Accra Kitchen', loadComponent: () => import('./features/dashboard/dashboard').then(m => m.Dashboard) },
    { path: 'orders', title: 'Orders · Accra Kitchen', loadComponent: () => import('./features/orders/orders').then(m => m.Orders) },
    { path: 'orders/:id', title: 'Order · Accra Kitchen', loadComponent: () => import('./features/orders/order-detail').then(m => m.OrderDetail) },
    { path: 'kitchen', title: 'Kitchen · Accra Kitchen', canActivate: [allowed('progress')], loadComponent: () => import('./features/kitchen/kitchen').then(m => m.Kitchen) },
    { path: 'payments', title: 'Payment review · Accra Kitchen', canActivate: [allowed('payments')], loadComponent: () => import('./features/payments/payments').then(m => m.Payments) },
    { path: 'handoffs', title: 'Waiting for staff · Accra Kitchen', canActivate: [allowed('customers')], loadComponent: () => import('./features/customers/handoffs').then(m => m.Handoffs) },
    { path: 'customers', title: 'Customers · Accra Kitchen', canActivate: [allowed('customers')], loadComponent: () => import('./features/customers/customers').then(m => m.Customers) },
    { path: 'customers/:id', title: 'Customer · Accra Kitchen', canActivate: [allowed('customers')], loadComponent: () => import('./features/customers/customer-detail').then(m => m.CustomerDetail) },
    { path: 'menu', title: 'Menu · Accra Kitchen', canActivate: [allowed('menu')], loadComponent: () => import('./features/menu/menu').then(m => m.Menu) },
    { path: 'reports', title: 'Reports · Accra Kitchen', canActivate: [allowed('reports')], loadComponent: () => import('./features/reports/reports').then(m => m.Reports) },
    { path: 'events', title: 'Failed events · Accra Kitchen', canActivate: [allowed('events')], loadComponent: () => import('./features/settings/events').then(m => m.Events) },
    { path: 'settings', title: 'Settings · Accra Kitchen', canActivate: [allowed('settings')], loadComponent: () => import('./features/settings/settings').then(m => m.SettingsPage) },
    { path: 'staff', title: 'Staff · Accra Kitchen', canActivate: [allowed('owner')], loadComponent: () => import('./features/settings/staff').then(m => m.StaffPage) },
    { path: 'activity', title: 'Audit log · Accra Kitchen', canActivate: [allowed('owner')], loadComponent: () => import('./features/settings/activity').then(m => m.Activity) },
    { path: 'account', title: 'Your account · Accra Kitchen', loadComponent: () => import('./features/auth/account').then(m => m.Account) },
    { path: 'no-access', title: 'No access · Accra Kitchen', loadComponent: () => import('./features/auth/no-access').then(m => m.NoAccess) },
  ] },
  { path: '**', redirectTo: '' }
];
