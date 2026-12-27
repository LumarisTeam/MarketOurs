/** 绑定第三方身份时使用的保存位置，不会与学校标识相同。 */
export const BIND_FLOW = '~bind';

/** 第三方登录与绑定的发起方校验（PKCE S256）。原值只留在发起的标签页，兑换一次后删除。 */
const key = (slug: string) => `mo:v2:oauth-verifier:${slug}`;
const base64url = (bytes: Uint8Array) => btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');

export async function beginOAuth(slug: string): Promise<string> {
  const verifier = base64url(crypto.getRandomValues(new Uint8Array(32)));
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier));
  sessionStorage.setItem(key(slug), verifier);
  return base64url(new Uint8Array(digest));
}

export function takeOAuthVerifier(slug: string): string | null {
  const verifier = sessionStorage.getItem(key(slug));
  sessionStorage.removeItem(key(slug));
  return verifier;
}
