/**
 * 浏览器推送。后端只支持与移动端会话绑定的推送渠道，网页不再订阅。
 * 仅用于清除旧版遗留的订阅，避免已退出的账号继续收到通知。
 */
export async function dropLegacyPushSubscription(): Promise<void> {
  if (!('serviceWorker' in navigator)) return
  try {
    const registration = await navigator.serviceWorker.getRegistration()
    await (await registration?.pushManager?.getSubscription())?.unsubscribe()
  } catch {
    // 浏览器不支持或已无订阅。
  }
}
