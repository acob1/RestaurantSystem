import { Pipe, PipeTransform } from '@angular/core';

export function formatMoney(minor: number): string {
  const cents = Math.abs(minor);
  return `${minor < 0 ? '−' : ''}GHS ${Math.trunc(cents / 100).toLocaleString('en-GB')}.${String(cents % 100).padStart(2, '0')}`;
}
/** Reads "45" or "45.50" as pesewas without floating-point arithmetic. Null means it is not a valid amount. */
export function toMinor(text: string): number | null {
  const match = /^(\d{1,7})(?:\.(\d{1,2}))?$/.exec(text.trim());
  return match ? Number(match[1]) * 100 + Number((match[2] ?? '').padEnd(2, '0')) : null;
}
export const fromMinor = (minor: number) => `${Math.trunc(minor / 100)}.${String(minor % 100).padStart(2, '0')}`;

@Pipe({ name: 'money' })
export class MoneyPipe implements PipeTransform { transform(minor: number | null | undefined) { return minor === null || minor === undefined ? '—' : formatMoney(minor); } }

const LABELS: Record<string, string> = { PaymentUnderReview: 'Payment under review', OutForDelivery: 'Out for delivery', AwaitingPayment: 'Awaiting payment', AwaitingConfirmation: 'Awaiting confirmation',
  HandedOff: 'With staff', MoMo: 'Mobile Money', BankTransfer: 'Bank transfer', Processing: 'Under review', RefundDue: 'Refund due', RefundProblem: 'Refund problem', Mismatch: 'Does not match', Paid: 'Paid' };
export const label = (value: string) => LABELS[value] ?? value;
@Pipe({ name: 'label' })
export class LabelPipe implements PipeTransform { transform(value: string) { return label(value); } }

/** Up to two letters for an avatar; a phone number gives its last two digits. */
@Pipe({ name: 'initials' })
export class InitialsPipe implements PipeTransform {
  transform(name: string) { return /^[+\d\s]+$/.test(name) ? name.trim().slice(-2) : name.trim().split(/\s+/).slice(0, 2).map(x => [...x][0] ?? '').join('').toUpperCase(); }
}

/** All times are shown in restaurant time, whatever the device uses. */
@Pipe({ name: 'when' })
export class WhenPipe implements PipeTransform {
  transform(value: string | null | undefined) {
    return value ? new Intl.DateTimeFormat('en-GB', { timeZone: 'Africa/Accra', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }).format(new Date(value)) : '—';
  }
}
export const accraDay = (offsetDays = 0) => new Date(Date.now() + offsetDays * 86_400_000).toISOString().slice(0, 10); // Accra is UTC all year.
