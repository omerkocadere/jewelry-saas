import { Injectable } from '@angular/core';
import { EMPTY, Observable, filter, fromEvent, map, share } from 'rxjs';

// The three auth events that can be sent between browser tabs:
// LOGIN           → A user logged in on another tab
// LOGOUT          → A user logged out on another tab
// SESSION_UPDATED → Profile or impersonation changed on another tab
export type CrossTabMessageType = 'LOGIN' | 'LOGOUT' | 'SESSION_UPDATED';

// The shape of every message sent through the BroadcastChannel
export interface CrossTabAuthMessage {
  type: CrossTabMessageType; // Which event happened
}

/**
 * Cross-Tab Authentication Channel — BroadcastChannel transport
 *
 * Pure transport layer: broadcasts and receives auth events across browser tabs.
 * AuthService subscribes to messages$ and orchestrates the actual state changes.
 *
 * SSR safe: BroadcastChannel is a browser-only API.
 * On the server (SSR) the global BroadcastChannel class does not exist,
 * so we check `typeof BroadcastChannel` at construction time.
 * If it's missing, channel stays null and everything gracefully no-ops.
 */
@Injectable({ providedIn: 'root' })
export class CrossTabAuthChannel {
  // Create a BroadcastChannel named 'kuyumsmart-auth'.
  // If running on the server (SSR), BroadcastChannel doesn't exist → store null.
  // null is used (instead of undefined) because TypeScript's `BroadcastChannel | null`
  // explicitly means "intentionally absent", and both optional chaining (?.) and
  // ternary checks work cleanly with it.
  private readonly channel: BroadcastChannel | null =
    typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel('kuyumsmart-auth');

  // Observable stream of messages arriving from OTHER tabs.
  // This tab's own broadcasts are NOT received here — BroadcastChannel only sends to other tabs.
  readonly messages$: Observable<CrossTabAuthMessage> = this.channel
    ? // Channel exists (browser environment) → create an Observable from native DOM events
      fromEvent<MessageEvent<CrossTabAuthMessage>>(this.channel, 'message').pipe(
        // Extract the data payload from the raw MessageEvent wrapper
        map((event) => event.data),
        // Type guard: only pass through messages that have a valid 'type' string property.
        // This protects against malformed or unexpected messages.
        filter((data): data is CrossTabAuthMessage => !!data && typeof data.type === 'string'),
        // share() multicasts the source Observable so that multiple subscribers
        // reuse the same underlying event listener instead of creating one each.
        share(),
      )
    : // Channel is null (SSR) → return EMPTY, an Observable that emits nothing and completes.
      EMPTY;

  // Sends a message to all OTHER open tabs.
  // Optional chaining (?.) means: if channel is null (SSR), this is a no-op.
  broadcast(message: CrossTabAuthMessage): void {
    this.channel?.postMessage(message);
  }
}
