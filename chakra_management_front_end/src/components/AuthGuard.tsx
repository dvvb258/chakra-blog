import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { Button, Result, Space, Spin } from 'antd'
import { useAuthStore } from '@/stores/authStore'
import { getFirstAuthorizedRoute, isAdminRole } from '@/utils/permission'

interface AuthGuardProps {
  children: React.ReactNode
  requireAdmin?: boolean
  path?: string
  requiredPermissions?: string[]
  requiredAnyPermissions?: string[]
}

export default function AuthGuard({
  children,
  requireAdmin = false,
  path,
  requiredPermissions,
  requiredAnyPermissions,
}: AuthGuardProps) {
  const isAuthenticated = useAuthStore((s) => s.isAuthenticated)
  const initialized = useAuthStore((s) => s.initialized)
  const user = useAuthStore((s) => s.user)
  const sessionError = useAuthStore((s) => s.sessionError)
  const restoreSession = useAuthStore((s) => s.restoreSession)
  const logout = useAuthStore((s) => s.logout)
  const location = useLocation()
  const navigate = useNavigate()

  if (!initialized) {
    return <Spin style={{ display: 'flex', justifyContent: 'center', marginTop: '20vh' }} />
  }

  if (!isAuthenticated) {
    return <Navigate to="/login" replace />
  }

  const handleLogoutAndRedirect = async () => {
    await logout()
    navigate('/login', { replace: true })
  }

  // 会话令牌存在但用户信息暂不可用时（例如网络或网关故障），原地展示可操作恢复视图，避免与 /login 互相重定向死循环
  if (!user) {
    return (
      <Result
        status="warning"
        title="无法加载当前账号信息"
        subTitle={sessionError || '认证会话校验未完成，请重试或重新登录。'}
        extra={
          <Space>
            <Button type="primary" onClick={() => void restoreSession()}>
              重新加载
            </Button>
            <Button onClick={() => void handleLogoutAndRedirect()}>退出登录</Button>
          </Space>
        }
      />
    )
  }

  const isAdmin = isAdminRole(user.role)
  const fallbackRoute = getFirstAuthorizedRoute(user.menus, isAdmin)

  const renderUnauthorized = () => {
    if (fallbackRoute !== '/login' && fallbackRoute !== location.pathname) {
      return <Navigate to={fallbackRoute} replace />
    }

    return (
      <Result
        status="403"
        title="暂无访问权限"
        subTitle="当前账号尚未分配该页面或任何可用管理菜单的访问权限，请联系管理员配置权限或切换账号。"
        extra={
          <Button type="primary" onClick={() => void handleLogoutAndRedirect()}>
            退出并切换账号
          </Button>
        }
      />
    )
  }

  // 1. 若明确要求管理员权限且当前用户并非 Admin，自动重定向到首个授权页面或展示无权限引导
  if (requireAdmin && !isAdmin) {
    return renderUnauthorized()
  }

  // 2. 动态菜单路径权限核验：非 Admin 用户核查是否被授权访问该菜单路由
  if (path && !isAdmin) {
    const hasMenuAccess = user.menus?.includes(path)
    if (!hasMenuAccess) {
      return renderUnauthorized()
    }
  }

  // 3. 细粒度按钮/操作权限核验（用于无对应侧边栏菜单项的子页面路由，如文章新建/编辑）
  if (!isAdmin) {
    const permissions = Array.isArray(user.permissions) ? user.permissions : []

    if (
      requiredPermissions &&
      requiredPermissions.length > 0 &&
      !requiredPermissions.every((code) => permissions.includes(code))
    ) {
      return renderUnauthorized()
    }

    if (
      requiredAnyPermissions &&
      requiredAnyPermissions.length > 0 &&
      !requiredAnyPermissions.some((code) => permissions.includes(code))
    ) {
      return renderUnauthorized()
    }
  }

  return <>{children}</>
}
