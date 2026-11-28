import * as signalR from '@microsoft/signalr'
import { apiUrl } from '@/services/apiBase'

// Relative URL: served through the same nginx (or dev server) that serves the
// SPA, which is why nginx.conf forwards /promotionsHub with the Upgrade headers.
// The Portfolio demo build resolves it against the API's own origin instead.
const connection = new signalR.HubConnectionBuilder()
  .withUrl(apiUrl('/promotionsHub'), {
    withCredentials: true,
  })
  .withAutomaticReconnect()
  .build()

export async function startSignalR() {
  if (connection.state === signalR.HubConnectionState.Disconnected) {
    await connection.start()
  }
}

export function onPromotionsChanged(callback: () => void) {
  connection.on('PromotionsChanged', callback)
}
