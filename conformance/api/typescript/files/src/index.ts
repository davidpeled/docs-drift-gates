/** A billing client. */
export class Client {
  /**
   * Creates a client.
   *
   * @param endpoint - Where the API lives.
   */
  constructor(endpoint: string) {
    this.endpoint = endpoint;
  }

  /** The API endpoint. */
  readonly endpoint: string;

  timeout = 30;

  /**
   * Sends an invoice.
   *
   * @param invoiceId - The invoice.
   * @param retries - How often to retry.
   */
  send(id: string, retries: number): void {}

  /** @internal */
  debug(): void {}

  private secret(): void {}
}

/**
 * Adds two numbers.
 *
 * @param a - The first.
 */
export function add(a: number, b: number): number {
  return a + b;
}

/** Subtracts, documenting no parameters, which is allowed by default. */
export function subtract(a: number, b: number): number {
  return a - b;
}

export function undocumented(): void {}

/**
 * Destructured parameters take any one name.
 *
 * @param options - The options.
 */
export function configure({ verbose }: { verbose: boolean }): boolean {
  return verbose;
}

export interface Options {
  /** Verbose output. */
  verbose: boolean;
  retries: number;
}

/** A status. */
export enum Status {
  /** Paid. */
  Paid,
  Open,
}

export const VERSION = "1.0.0";

/** Overloads: the doc on the first covers the others. */
export function parse(text: string): number;
export function parse(text: string, radix: number): number;
export function parse(text: string, radix = 10): number {
  return Number.parseInt(text, radix);
}

/** @internal */
export function hidden(): void {}

export { helper as renamedHelper } from "./helper.js";
