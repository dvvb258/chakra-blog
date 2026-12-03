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
 * 解析路由查询参数中的正整数页码（拦截小数、负数、NaN 等非法值，防止透传触发后端 400）
 */
export function parsePositiveInt(value: string | string[] | null | undefined, fallback = 1): number {
  const raw = Array.isArray(value) ? value[0] : value
  if (typeof raw !== 'string') return fallback
  const trimmed = raw.trim()
  if (!/^\d+$/.test(trimmed)) return fallback
  const parsed = Number.parseInt(trimmed, 10)
  return Number.isSafeInteger(parsed) && parsed >= 1 ? parsed : fallback
}

/**
 * 判断图片链接是否应跳过 Next.js 内置 /_next/image 代理（外部链接或 SVG 矢量资源直接原样加载）
 */
export function isExternalUrl(url?: string | null): boolean {
  if (!url) return false
  const trimmed = url.trim()
  return /^https?:\/\//i.test(trimmed) || /\.svg(?:[?#]|$)/i.test(trimmed)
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
