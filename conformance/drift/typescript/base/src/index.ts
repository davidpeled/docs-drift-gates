/** Charges a card. */
export function charge(amount: number): void {}

/** Refunds a payment. */
export function refund(id: string): void {}

/** Voids a payment. */
export function voidPayment(id: string): void {}

/** Formats an amount. */
export function format(amount: number): string {
  return String(amount);
}

/** Removed in this change. */
export function legacy(): void {}

/** A client. */
export class Client {
  /** Connects. */
  connect(): void {}
}
