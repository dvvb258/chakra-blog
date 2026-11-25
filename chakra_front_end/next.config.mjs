/** @type {import('next').NextConfig} */
// 可选：通过 NEXT_PUBLIC_IMAGE_DOMAINS="cdn.example.com,oss.example.com" 显式开放需要经过 /_next/image 压缩的外链域名；
// 未配置时默认不开放泛域名代理（所有外链 <Image> 均已使用 unoptimized 直连渲染，避免 /_next/image 成为 SSRF 与图片压缩放大入口）。
const allowedImageDomains = (process.env.NEXT_PUBLIC_IMAGE_DOMAINS || '')
  .split(',')
  .map((item) => item.trim())
  .filter(Boolean)

const nextConfig = {
  reactStrictMode: true,
  output: 'standalone',
  images: {
    // 启用 sharp 图片优化（本地 /images 与 /uploads 资源自动压缩、转 WebP/AVIF、按需裁剪）
    formats: ['image/avif', 'image/webp'],
    remotePatterns: allowedImageDomains.map((hostname) => ({
      protocol: 'https',
      hostname,
    })),
  },
  // 反向代理：客户端请求 /api/* 与 /uploads/* 时，Next.js 在集群/容器内网直接转发给 .NET WebAPI
  async rewrites() {
    const internalApi =
      process.env.INTERNAL_API_BASE_URL ||
      'http://localhost:5000/api'
    const apiHostBase = internalApi.replace(/\/api\/?$/, '').replace(/\/$/, '')

    return [
      {
        source: '/api/:path*',
        destination: `${internalApi.replace(/\/$/, '')}/:path*`,
      },
      {
        source: '/uploads/:path*',
        destination: `${apiHostBase}/uploads/:path*`,
      },
    ]
  },
}

export default nextConfig
