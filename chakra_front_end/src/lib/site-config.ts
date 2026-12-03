import type { Metadata } from 'next'
import {
  applySiteConfig,
  defaultSiteConfig,
  resolveSiteConfigWithOverrides,
  type SiteConfig,
  type SiteConfigOverrides,
} from '@/config/site'
import { getApiBaseUrl } from './api'
import { resolveSafeExternalUrl, resolveSafeImageUrl, sanitizeEmailAddress } from './url-safety'

/**
 * 站点配置缓存时长（毫秒）：后台保存后最迟 60 秒在所有实例生效
 */
const CACHE_TTL_MS = 60_000

/**
 * 后端接口不可用时的兜底重试间隔（毫秒），避免每次请求都等待超时
 */
const ERROR_RETRY_MS = 10_000

interface CacheEntry {
  value: SiteConfig
  expiresAt: number
}

let cache: CacheEntry | null = null
let inFlight: Promise<SiteConfig> | null = null

/**
 * 服务端获取站点配置（读取后端公开接口，合并到代码默认值）。
 *
 * 设计要点：
 * 1. 任何异常（后端不可用、返回格式异常）都回退到代码默认值，保证页面可用；
 * 2. 结果缓存 60 秒，避免每次 SSR 都打后端；
 * 3. 同进程内并发请求共享一次网络调用。
 */
export async function getSiteConfig(): Promise<SiteConfig> {
  const now = Date.now()
  if (cache && cache.expiresAt > now) {
    applySiteConfig(cache.value)
    return cache.value
  }

  if (!inFlight) {
    inFlight = fetchSiteConfig().finally(() => {
      inFlight = null
    })
  }

  const value = await inFlight
  // 同步服务端共享配置，供同一次渲染中的其他服务端组件（含 api.ts 的默认作者/封面）读取
  applySiteConfig(value)
  return value
}

/**
 * 保存后立即失效缓存（管理端触发，可选）
 */
export function invalidateSiteConfigCache(): void {
  cache = null
}

async function fetchSiteConfig(): Promise<SiteConfig> {
  const controller = new AbortController()
  const timeoutId = setTimeout(() => controller.abort(), 3000)

  try {
    const response = await fetch(`${getApiBaseUrl().replace(/\/$/, '')}/settings/site`, {
      cache: 'no-store',
      signal: controller.signal,
      headers: { Accept: 'application/json' },
    })

    if (!response.ok) {
      throw new Error(`站点设置接口响应异常：HTTP ${response.status}`)
    }

    const payload = (await response.json()) as { data?: SiteConfigOverrides | null }
    const value = normalizeSiteConfig(resolveSiteConfigWithOverrides(payload?.data ?? {}))
    cache = { value, expiresAt: Date.now() + CACHE_TTL_MS }
    return value
  } catch (error) {
    // 后端不可用时回退默认配置，并缩短缓存时间以便尽快恢复
    if (process.env.NODE_ENV !== 'production') {
      console.warn('[site-config] 读取站点设置失败，已回退默认配置：', error)
    }

    const value = normalizeSiteConfig(resolveSiteConfigWithOverrides({}))
    cache = { value, expiresAt: Date.now() + ERROR_RETRY_MS }
    return value
  } finally {
    clearTimeout(timeoutId)
  }
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/**
 * 站点配置安全规范化：
 * 1. 站点 URL 非绝对 HTTP(S) 地址时回退默认值，避免 new URL() 抛错导致整页 500
 * 2. 站点头像、默认封面与插画图标等图片路径仅允许安全相对路径或 HTTP(S) 外链，防后台误填或畸形字符串触发 Next.js <Image> 崩溃
 * 3. 对嵌套对象/数组做结构容错校验，防止高级 JSON 写入非预期类型导致 SSR 异常
 */
function normalizeSiteConfig(config: SiteConfig): SiteConfig {
  const rawUrl = typeof config.url === 'string' ? config.url.trim().replace(/\/+$/, '') : ''
  let safeUrl = defaultSiteConfig.url.replace(/\/+$/, '')
  try {
    const parsed = new URL(rawUrl)
    if (parsed.protocol === 'http:' || parsed.protocol === 'https:') {
      safeUrl = rawUrl
    }
  } catch {
    // 忽略解析异常，走默认值
  }

  const themePreset = config.themePreset === 'anime' ? 'anime' : 'tech'
  const startupLoaderObj = isPlainObject(config.startupLoader) ? config.startupLoader : defaultSiteConfig.startupLoader
  const notFoundObj = isPlainObject(config.notFound) ? config.notFound : defaultSiteConfig.notFound
  const backToTopObj = isPlainObject(config.backToTop) ? config.backToTop : defaultSiteConfig.backToTop
  const heroObj = isPlainObject(config.hero) ? config.hero : defaultSiteConfig.hero
  const homeObj = isPlainObject(config.home) ? config.home : defaultSiteConfig.home
  const socialsObj = isPlainObject(config.socials) ? config.socials : defaultSiteConfig.socials
  const aboutObj = isPlainObject(config.about) ? config.about : defaultSiteConfig.about
  const skills = Array.isArray(aboutObj.skills) ? aboutObj.skills : defaultSiteConfig.about.skills

  return {
    ...defaultSiteConfig,
    ...config,
    themePreset,
    url: safeUrl,
    keywords: Array.isArray(config.keywords) ? config.keywords : defaultSiteConfig.keywords,
    avatar: resolveSafeImageUrl(config.avatar, defaultSiteConfig.avatar),
    defaultCover: resolveSafeImageUrl(config.defaultCover, defaultSiteConfig.defaultCover),
    favicon: resolveSafeImageUrl(config.favicon, defaultSiteConfig.favicon),
    hero: { ...defaultSiteConfig.hero, ...heroObj },
    home: { ...defaultSiteConfig.home, ...homeObj },
    socials: {
      ...defaultSiteConfig.socials,
      ...socialsObj,
      github: resolveSafeExternalUrl(socialsObj.github),
      email: sanitizeEmailAddress(socialsObj.email),
    },
    about: {
      ...defaultSiteConfig.about,
      ...aboutObj,
      skills,
    },
    startupLoader: {
      ...defaultSiteConfig.startupLoader,
      ...startupLoaderObj,
      icon: resolveSafeImageUrl(startupLoaderObj.icon, defaultSiteConfig.startupLoader.icon),
    },
    notFound: {
      ...defaultSiteConfig.notFound,
      ...notFoundObj,
      image: resolveSafeImageUrl(notFoundObj.image, defaultSiteConfig.notFound.image),
    },
    backToTop: {
      ...defaultSiteConfig.backToTop,
      ...backToTopObj,
      icon: resolveSafeImageUrl(backToTopObj.icon, defaultSiteConfig.backToTop.icon),
    },
  }
}

/**
 * 基于站点基准地址拼接标准规范 URL（与 sitemap.xml 保持一致，无多余尾斜杠）
 */
export function buildCanonicalUrl(config: SiteConfig, path = '/'): string {
  const baseUrl = config.url.replace(/\/+$/, '')
  const normalizedPath = path === '/' ? '' : `/${path.replace(/^\/+/, '')}`
  return `${baseUrl}${normalizedPath}`
}

/**
 * 将相对资源路径补全为绝对站点 URL，供 JSON-LD 与 SEO Meta 使用
 */
export function toAbsoluteSiteUrl(config: SiteConfig, pathOrUrl: string): string {
  const trimmed = pathOrUrl.trim()
  if (/^https?:\/\//i.test(trimmed)) {
    return trimmed
  }
  return buildCanonicalUrl(config, trimmed || '/')
}

/**
 * 构建页面级 alternates 元数据（保留全站 RSS 声明；仅在传入当前页面路径时设置 canonical，避免子页面误继承首页）
 */
export function buildSiteAlternates(
  config: SiteConfig,
  canonicalPath?: string
): NonNullable<Metadata['alternates']> {
  const types: NonNullable<Metadata['alternates']>['types'] = {
    'application/rss+xml': `${config.url.replace(/\/+$/, '')}/feed.xml`,
  }

  if (!canonicalPath) {
    return { types }
  }

  return {
    canonical: buildCanonicalUrl(config, canonicalPath),
    types,
  }
}
