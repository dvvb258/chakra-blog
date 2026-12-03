'use client'

import { useEffect } from 'react'
import { recordSystemVisit } from '@/lib/api'

export default function SiteTracker() {
  useEffect(() => {
    // 单次会话只上报一次系统访问，避免 SPA 内部路由切换刷量（兼容受限 storage 环境）
    let hasReported: string | null = null
    try {
      hasReported = sessionStorage.getItem('ba_visit_reported')
      if (!hasReported) {
        sessionStorage.setItem('ba_visit_reported', 'pending')
      }
    } catch {
      // storage 受限时继续尝试上报一次
    }

    if (!hasReported) {
      void recordSystemVisit()
        .then(() => {
          try {
            sessionStorage.setItem('ba_visit_reported', '1')
          } catch {
            // 忽略存储限制
          }
        })
        .catch((error: unknown) => {
          try {
            sessionStorage.removeItem('ba_visit_reported')
          } catch {
            // 忽略存储限制
          }
          console.error('访问量上报失败', error)
        })
    }
  }, [])

  return null
}
