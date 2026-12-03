import { getArticles } from '@/lib/api'
import { getSiteConfig } from '@/lib/site-config'
import type { Article } from '@/types'

function escapeCdata(str: string): string {
  return str.replace(/]]>/g, ']]]]><![CDATA[>')
}

function escapeXml(str: string): string {
  return str
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&apos;')
}

function toValidRfc2822Date(value?: string | null, fallback = new Date()): string {
  if (value) {
    const parsed = new Date(value)
    if (!Number.isNaN(parsed.getTime())) {
      return parsed.toUTCString()
    }
  }
  return fallback.toUTCString()
}

export async function createRssResponse(selfPath = '/feed.xml'): Promise<Response> {
  const config = await getSiteConfig()
  const baseUrl = config.url.replace(/\/+$/, '')
  let articles: Article[]

  try {
    const res = await getArticles({ page: 1, pageSize: 25 })
    articles = res?.items || []
  } catch (error) {
    console.error('[RSS Feed] 拉取文章列表异常:', error)
    // 上游内容服务不可用时返回 503 且禁止缓存，避免把空订阅源错误缓存长达数小时/一天
    return new Response('RSS feed temporarily unavailable', {
      status: 503,
      headers: {
        'Content-Type': 'text/plain; charset=utf-8',
        'Cache-Control': 'no-store',
      },
    })
  }

  const safeBaseUrl = escapeXml(baseUrl)
  const safeSelfUrl = escapeXml(`${baseUrl}${selfPath.startsWith('/') ? selfPath : `/${selfPath}`}`)
  const itemsXml = articles
    .map((article) => {
      const articleUrl = escapeXml(`${baseUrl}/articles/${article.id}`)
      const pubDate = toValidRfc2822Date(article.publishedAt || article.createdAt)
      const title = escapeCdata(article.title || '无标题')
      const summary = escapeCdata(article.summary || article.title || '')
      const author = escapeCdata(article.author || config.name)
      const category = escapeCdata(article.categoryName || '技术文章')

      return `    <item>
      <title><![CDATA[${title}]]></title>
      <link>${articleUrl}</link>
      <guid isPermaLink="true">${articleUrl}</guid>
      <pubDate>${pubDate}</pubDate>
      <dc:creator><![CDATA[${author}]]></dc:creator>
      <category><![CDATA[${category}]]></category>
      <description><![CDATA[${summary}]]></description>
    </item>`
    })
    .join('\n')

  const lastBuildDate = toValidRfc2822Date(
    articles[0]?.publishedAt || articles[0]?.createdAt
  )

  const rssXml = `<?xml version="1.0" encoding="UTF-8"?>
<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom" xmlns:dc="http://purl.org/dc/elements/1.1/">
  <channel>
    <title><![CDATA[${escapeCdata(config.title)}]]></title>
    <link>${safeBaseUrl}</link>
    <description><![CDATA[${escapeCdata(config.description)}]]></description>
    <language>zh-CN</language>
    <lastBuildDate>${lastBuildDate}</lastBuildDate>
    <atom:link href="${safeSelfUrl}" rel="self" type="application/rss+xml"/>
${itemsXml}
  </channel>
</rss>`

  return new Response(rssXml, {
    status: 200,
    headers: {
      'Content-Type': 'application/xml; charset=utf-8',
      'Cache-Control': 'public, s-maxage=3600, stale-while-revalidate=86400',
    },
  })
}
