import { createRssResponse } from '@/lib/rss'

export const dynamic = 'force-dynamic'

export async function GET() {
  return createRssResponse('/rss.xml')
}
