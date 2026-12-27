/// <reference lib="webworker" />

import { clientsClaim } from 'workbox-core'
import { cleanupOutdatedCaches, createHandlerBoundToURL, precacheAndRoute, type PrecacheEntry } from 'workbox-precaching'
import { NavigationRoute, registerRoute } from 'workbox-routing'

declare const self: ServiceWorkerGlobalScope & {
  __WB_MANIFEST?: Array<PrecacheEntry | string>
}

/** 旧版曾缓存接口响应与图片，可能含有已退出账号的数据。 */
const RETIRED_CACHES = ['api-cache', 'image-cache']

self.skipWaiting()
clientsClaim()

// 只缓存构建产物。接口、附件与图片一律直接走网络，从不写入缓存。
precacheAndRoute(self.__WB_MANIFEST ?? [])
cleanupOutdatedCaches()
registerRoute(new NavigationRoute(createHandlerBoundToURL('/index.html'), { denylist: [/^\/v2\//, /^\/api\//, /^\/uploads\//, /\.[a-z0-9]+$/i] }))

self.addEventListener('activate', (event) => {
  event.waitUntil(Promise.all(RETIRED_CACHES.map((name) => caches.delete(name))))
})

/** 通知只能打开本站的相对地址；目标学校由地址决定，打开后重新鉴权。 */
function landing(value: unknown): string {
  return typeof value === 'string' && /^\/(?![/\\])/.test(value) ? value : '/'
}

self.addEventListener('push', (event) => {
  let payload: { title?: string; body?: string; url?: string; deepLink?: string; data?: { deepLink?: string } } = {}
  try {
    payload = event.data?.json() ?? {}
  } catch {
    // 无法识别的内容不显示给用户。
  }
  event.waitUntil(self.registration.showNotification(payload.title ?? '光汇', {
    body: payload.body ?? '',
    icon: '/pwa-icons/icon-192x192.png',
    badge: '/pwa-icons/icon-192x192.png',
    data: { url: landing(payload.data?.deepLink ?? payload.deepLink ?? payload.url) },
  }))
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const url = new URL(landing(event.notification.data?.url), self.location.origin).href
  event.waitUntil((async () => {
    const windows = await self.clients.matchAll({ type: 'window' })
    const open = windows.find((client) => client.url === url)
    return open ? open.focus() : self.clients.openWindow(url)
  })())
})
