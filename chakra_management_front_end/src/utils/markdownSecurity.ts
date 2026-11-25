import type { MDEditorProps } from '@uiw/react-md-editor'
import rehypeSanitize, { defaultSchema } from 'rehype-sanitize'

const SAFE_MARKDOWN_PROTOCOLS = new Set(['http:', 'https:', 'mailto:', 'tel:'])

/**
 * 过滤 Markdown 链接与图片 URL，防止 @uiw/react-markdown-preview 默认直通 url => url 放行 javascript: 伪协议
 */
export function sanitizeMarkdownUrl(url: string): string {
  const trimmed = url.trim()
  if (!trimmed) return ''

  // 允许页内锚点与单斜杠站内相对路径（如 /uploads/2026/11/xxx.png，排除 // 协议相对跳转）
  if (trimmed.startsWith('#') || (trimmed.startsWith('/') && !trimmed.startsWith('//'))) {
    return trimmed
  }

  try {
    const parsed = new URL(trimmed)
    return SAFE_MARKDOWN_PROTOCOLS.has(parsed.protocol) ? trimmed : ''
  } catch {
    // 仅放行不含冒号或空白的纯相对路径，防止大小写/空白混淆绕过协议检查
    return !/[\s:]/.test(trimmed) ? trimmed : ''
  }
}

/**
 * MDEditor 实时预览安全选项（接入 rehype-sanitize 白名单过滤 + 安全 URL 协议转换，防范存储型 XSS）
 */
export const MARKDOWN_PREVIEW_OPTIONS: NonNullable<MDEditorProps['previewOptions']> = {
  rehypePlugins: [[rehypeSanitize, defaultSchema]],
  urlTransform: sanitizeMarkdownUrl,
}
