import { createRssResponse } from '@/lib/rss'

export const dynamic = 'force-dynamic'

export async function GET() {
  return createRssResponse('/feed.xml')
}
