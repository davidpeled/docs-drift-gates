/** Charges a card. */
export function charge(amount: number, currency: string): void {}

/** Refunds a payment, in part when `amount` is given. */
export function refund(id: string, amount?: number): void {}

/** Voids a payment. */
export function voidPayment(id: string, reason: string): void {}

/** Formats an amount. */
export function format(
  amount: number,
): string {
  return String(amount);
}

/**
 * A client. See {@link Client.connect} and {@link legacy}.
 */
export class Client {
  /** Connects. */
  connect(): void {}
}
