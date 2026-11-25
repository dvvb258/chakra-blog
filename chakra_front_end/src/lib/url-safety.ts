/**
 * 判断 ID 是否为合法的非负十进制雪花 ID（防路由路径拼接注入与无效请求）
 */
export function isValidSnowflakeId(id: string | number | null | undefined): boolean {
  if (id === null || id === undefined) return false
  const normalized = String(id).trim()
  return /^\d{1,20}$/.test(normalized)
}

/**
 * 规范化雪花 ID 字符串；非法时返回 null
 */
export function normalizeSnowflakeId(id: string | number | null | undefined): string | null {
  if (!isValidSnowflakeId(id)) return null
  return String(id).trim()
}

/**
 * 判断是否为外部 HTTP(S) 图片或资源链接
 */
export function isExternalUrl(url?: string | null): boolean {
  if (!url) return false
  return /^https?:\/\//i.test(url.trim())
}

/**
 * 校验图片 URL 是否安全且可被 Next.js <Image> 正常解析：
 * - 允许单斜杠开头的站内相对路径（如 /uploads/xxx.png，排除 // 协议相对跳转）
 * - 允许完整的 http:// 或 https:// 外链
 * - 拒绝 javascript:、data:、缺前导斜杠等畸形输入
 */
export function isSafeImageUrl(url?: string | null): url is string {
  if (typeof url !== 'string') return false
  const trimmed = url.trim()
  if (!trimmed) return false

  if (trimmed.startsWith('/')) {
    return !trimmed.startsWith('//')
  }

  try {
    const parsed = new URL(trimmed)
    return parsed.protocol === 'http:' || parsed.protocol === 'https:'
  } catch {
    return false
  }
}

/**
 * 将图片路径清洗为安全的 Next.js <Image> src，异常输入自动回退默认值避免整页 500
 */
export function resolveSafeImageUrl(
  url?: string | null,
  fallback = '/favicon.svg'
): string {
  if (isSafeImageUrl(url)) {
    return url.trim()
  }
  if (isSafeImageUrl(fallback)) {
    return fallback.trim()
  }
  return '/favicon.svg'
}
