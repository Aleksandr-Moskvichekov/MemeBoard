import { useEffect, useMemo, useState } from 'react'
import Keycloak from 'keycloak-js'
import {
  Link,
  Navigate,
  Route,
  Routes,
  useLocation,
  useNavigate,
  useParams,
} from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { API_BASE_URL, apiRequest } from './api'
import './App.css'

const PAGE_SIZE = 12

function App() {
  const keycloak = useMemo(() => new Keycloak({
    url: import.meta.env.VITE_KEYCLOAK_URL || 'http://localhost:8080',
    realm: import.meta.env.VITE_KEYCLOAK_REALM || 'memehub',
    clientId: import.meta.env.VITE_KEYCLOAK_CLIENT_ID || 'memehub-frontend',
  }), [])
  const [auth, setAuth] = useState({ ready: false, authenticated: false, error: '' })

  useEffect(() => {
    let active = true
    keycloak.init({ onLoad: 'check-sso', pkceMethod: 'S256', checkLoginIframe: false })
      .then((authenticated) => {
        if (active) setAuth({ ready: true, authenticated, error: '' })
      })
      .catch((error) => {
        if (active) setAuth({ ready: true, authenticated: false, error: error.message || 'Не удалось подключиться к Keycloak.' })
      })
    return () => { active = false }
  }, [keycloak])

  return (
    <div className="app-shell">
      <Header auth={auth} keycloak={keycloak} />
      <main className="page-container">
        {auth.error && <div className="notice notice-error">{auth.error} Публичную ленту можно просматривать, но вход временно недоступен.</div>}
        <Routes>
          <Route path="/" element={<MemeCollection kind="feed" auth={auth} keycloak={keycloak} />} />
          <Route path="/likes" element={<MemeCollection kind="likes" auth={auth} keycloak={keycloak} />} />
          <Route path="/my-memes" element={<MyMemes auth={auth} keycloak={keycloak} />} />
          <Route path="/memes/:memeId" element={<MemeDetails auth={auth} keycloak={keycloak} />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </main>
      <footer className="site-footer">MemeBoard <span>·</span> место, где мемы находят своих</footer>
    </div>
  )
}

function Header({ auth, keycloak }) {
  const queryClient = useQueryClient()
  const profile = useQuery({
    queryKey: ['profile'],
    queryFn: () => apiRequest('/api/v1/me', { keycloak }),
    enabled: auth.authenticated,
    retry: false,
  })
  const username = profile.data?.username || keycloak.tokenParsed?.preferred_username || 'Пользователь'

  const signIn = () => keycloak.login({ redirectUri: window.location.href })
  const signUp = () => keycloak.register({ redirectUri: window.location.href })
  const signOut = async () => {
    await keycloak.logout({ redirectUri: window.location.origin })
    queryClient.clear()
  }

  return (
    <header className="site-header">
      <div className="header-inner">
        <Link className="brand" to="/" aria-label="MemeBoard — на главную">
          <span className="brand-mark">M</span><span>MemeBoard</span>
        </Link>
        <nav className="main-nav" aria-label="Основная навигация">
          <Link to="/" className="nav-link">Лента</Link>
          <Link to="/likes" className="nav-link">♡ <span>Понравившиеся</span></Link>
          {auth.authenticated && <Link to="/my-memes" className="nav-link">Мои мемы</Link>}
        </nav>
        <div className="header-account">
          {auth.authenticated ? (
            <>
              <Link to="/my-memes" className="user-chip"><span className="avatar">{username.slice(0, 1).toUpperCase()}</span><span className="username">{username}</span></Link>
              <button className="button button-quiet button-small" onClick={signOut}>Выйти</button>
            </>
          ) : (
            <>
              <button className="button button-quiet button-small" onClick={signUp}>Регистрация</button>
              <button className="button button-primary button-small" onClick={signIn}>Войти</button>
            </>
          )}
        </div>
      </div>
    </header>
  )
}

function MemeCollection({ kind, auth, keycloak }) {
  const [page, setPage] = useState(1)
  const queryClient = useQueryClient()
  const config = {
    feed: { title: 'Свежие мемы', subtitle: 'Самое смешное — прямо сейчас.', path: '/api/v1/memes' },
    likes: { title: 'Понравившиеся', subtitle: 'Мемы, которые вы сохранили сердечком.', path: '/api/v1/me/likes', requiresAuth: true },
  }[kind]
  const query = useQuery({
    queryKey: [kind, page],
    queryFn: () => apiRequest(`${config.path}?page=${page}&pageSize=${PAGE_SIZE}`, { keycloak }),
    enabled: kind === 'feed' || auth.authenticated,
  })

  return (
    <>
      <section className="page-heading">
        <div><p className="eyebrow">MEMEBOARD COMMUNITY</p><h1>{config.title}</h1><p className="page-subtitle">{config.subtitle}</p></div>
        {auth.authenticated && <Link className="button button-primary" to="/my-memes" state={{ openUpload: true }}>＋ <span>Опубликовать мем</span></Link>}
      </section>
      {config.requiresAuth && !auth.authenticated ? <LoginPrompt keycloak={keycloak} /> : (
        <>
          {query.isLoading ? <Loading /> : query.error ? <ErrorPanel error={query.error} onRetry={() => queryClient.invalidateQueries({ queryKey: [kind, page] })} /> : (
            <>
              {query.data?.items?.length ? <MemeGrid memes={query.data.items} auth={auth} keycloak={keycloak} /> : <EmptyState title={kind === 'likes' ? 'Пока нет понравившихся мемов' : 'Здесь пока пусто'} text={kind === 'likes' ? 'Поставьте сердечко мему, и он появится здесь.' : 'Загляните сюда позже или опубликуйте первый мем.'} />}
              {query.data?.totalCount > PAGE_SIZE && <Pagination page={page} pageSize={PAGE_SIZE} totalCount={query.data.totalCount} onChange={setPage} />}
            </>
          )}
        </>
      )}
    </>
  )
}

function MyMemes({ auth, keycloak }) {
  const [page, setPage] = useState(1)
  const location = useLocation()
  const [uploadOpen, setUploadOpen] = useState(() => Boolean(location.state?.openUpload))
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  useEffect(() => {
    if (location.state?.openUpload) {
      navigate(location.pathname, { replace: true, state: null })
    }
  }, [location.pathname, location.state, navigate])
  const query = useQuery({
    queryKey: ['myMemes', page],
    queryFn: () => apiRequest(`/api/v1/me/memes?page=${page}&pageSize=${PAGE_SIZE}`, { keycloak }),
    enabled: auth.authenticated,
  })

  if (!auth.authenticated) return <LoginPrompt keycloak={keycloak} />

  return (
    <>
      <section className="page-heading">
        <div><p className="eyebrow">ВАША КОЛЛЕКЦИЯ</p><h1>Мои мемы</h1><p className="page-subtitle">Загружайте, делитесь и собирайте реакции.</p></div>
        <button className="button button-primary" onClick={() => setUploadOpen((open) => !open)}>{uploadOpen ? 'Закрыть форму' : '＋ Опубликовать мем'}</button>
      </section>
      {uploadOpen && <UploadForm keycloak={keycloak} onUploaded={(meme) => { setUploadOpen(false); queryClient.invalidateQueries({ queryKey: ['myMemes'] }); queryClient.invalidateQueries({ queryKey: ['feed'] }); navigate(`/memes/${meme.id}`) }} />}
      {query.isLoading ? <Loading /> : query.error ? <ErrorPanel error={query.error} onRetry={() => queryClient.invalidateQueries({ queryKey: ['myMemes', page] })} /> : (
        <>
          {query.data?.items?.length ? <MemeGrid memes={query.data.items} auth={auth} keycloak={keycloak} /> : <EmptyState title="Вы ещё не публиковали мемы" text="Добавьте изображение и поделитесь им с сообществом." action={<button className="button button-primary" onClick={() => setUploadOpen(true)}>Опубликовать первый мем</button>} />}
          {query.data?.totalCount > PAGE_SIZE && <Pagination page={page} pageSize={PAGE_SIZE} totalCount={query.data.totalCount} onChange={setPage} />}
        </>
      )}
    </>
  )
}

function UploadForm({ keycloak, onUploaded }) {
  const [title, setTitle] = useState('')
  const [file, setFile] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  async function submit(event) {
    event.preventDefault()
    setError('')
    if (!file) return setError('Выберите изображение.')
    if (file.size > 10 * 1024 * 1024) return setError('Размер файла не должен превышать 10 МБ.')
    const body = new FormData()
    body.append('title', title)
    body.append('file', file)
    setBusy(true)
    try {
      const meme = await apiRequest('/api/v1/memes', { method: 'POST', body, keycloak })
      onUploaded(meme)
    } catch (requestError) {
      setError(requestError.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form className="upload-panel" onSubmit={submit}>
      <div className="upload-copy"><span className="upload-icon">↥</span><div><h2>Новый мем</h2><p>JPEG, PNG или WebP · до 10 МБ</p></div></div>
      <label className="field-label">Подпись<input value={title} onChange={(event) => setTitle(event.target.value)} maxLength={120} required placeholder="Добавьте короткий заголовок" /></label>
      <label className="file-picker"><span>{file ? file.name : 'Выберите изображение'}</span><input type="file" accept="image/jpeg,image/png,image/webp" onChange={(event) => setFile(event.target.files?.[0] || null)} required /></label>
      {error && <p className="form-error">{error}</p>}
      <button className="button button-primary" disabled={busy}>{busy ? 'Публикуем…' : 'Опубликовать'}</button>
    </form>
  )
}

function MemeGrid({ memes, auth, keycloak }) {
  return <section className="meme-grid">{memes.map((meme) => <MemeCard key={meme.id} meme={meme} auth={auth} keycloak={keycloak} />)}</section>
}

function MemeCard({ meme, auth, keycloak }) {
  const queryClient = useQueryClient()
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const isLiked = Boolean(meme.isLiked)
  const isAdmin = keycloak.tokenParsed?.realm_access?.roles?.includes('admin') || false
  const canDelete = auth.authenticated && (isAdmin || meme.authorUsername === keycloak.tokenParsed?.preferred_username)

  async function toggleLike() {
    if (!auth.authenticated) return keycloak.login({ redirectUri: window.location.href })
    setBusy(true)
    setError('')
    try {
      await apiRequest(`/api/v1/memes/${meme.id}/likes`, { method: isLiked ? 'DELETE' : 'POST', keycloak })
      await invalidateMemeQueries(queryClient, meme.id)
    } catch (requestError) {
      setError(requestError.message)
    } finally {
      setBusy(false)
    }
  }

  async function deleteMeme() {
    if (!window.confirm('Удалить этот мем?')) return
    try {
      await apiRequest(`/api/v1/memes/${meme.id}`, { method: 'DELETE', keycloak })
      await invalidateMemeQueries(queryClient, meme.id)
    } catch (requestError) {
      setError(requestError.message)
    }
  }

  return (
    <article className="meme-card">
      <Link to={`/memes/${meme.id}`} className="card-image-link" aria-label={`Открыть мем: ${meme.title}`}>
        <img className="card-image" src={imageUrl(meme.id)} alt={meme.title} loading="lazy" />
      </Link>
      <div className="card-content">
        <Link className="card-title" to={`/memes/${meme.id}`}>{meme.title}</Link>
        <div className="card-meta"><span className="avatar avatar-small">{(meme.authorUsername || '?').slice(0, 1).toUpperCase()}</span><span>{meme.authorUsername}</span><span className="meta-dot">·</span><time>{formatDate(meme.createdAt)}</time></div>
        <div className="card-actions">
          <button className={`like-button ${isLiked ? 'is-liked' : ''}`} onClick={toggleLike} disabled={busy} aria-label={isLiked ? 'Убрать лайк' : 'Поставить лайк'}><span>{isLiked ? '♥' : '♡'}</span>{meme.likeCount}</button>
          <Link className="comment-count" to={`/memes/${meme.id}`}>▤ {meme.commentCount}</Link>
          {canDelete && <button className="icon-button delete-button" title="Удалить мем" onClick={deleteMeme}>⌫</button>}
        </div>
        {error && <p className="inline-error">{error}</p>}
      </div>
    </article>
  )
}

function MemeDetails({ auth, keycloak }) {
  const { memeId } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [comment, setComment] = useState('')
  const [replyParentId, setReplyParentId] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const memeQuery = useQuery({ queryKey: ['meme', memeId], queryFn: () => apiRequest(`/api/v1/memes/${memeId}`, { keycloak }) })
  const commentsQuery = useQuery({ queryKey: ['comments', memeId], queryFn: () => apiRequest(`/api/v1/memes/${memeId}/comments`, { keycloak }) })
  const meme = memeQuery.data
  const isAdmin = keycloak.tokenParsed?.realm_access?.roles?.includes('admin') || false
  const username = keycloak.tokenParsed?.preferred_username
  const canDeleteMeme = auth.authenticated && meme && (isAdmin || meme.authorUsername === username)

  async function toggleLike() {
    if (!auth.authenticated) return keycloak.login({ redirectUri: window.location.href })
    setError('')
    try {
      await apiRequest(`/api/v1/memes/${memeId}/likes`, { method: meme.isLiked ? 'DELETE' : 'POST', keycloak })
      await invalidateMemeQueries(queryClient, memeId)
    } catch (requestError) { setError(requestError.message) }
  }

  async function submitComment(event) {
    event.preventDefault()
    if (!auth.authenticated) return keycloak.login({ redirectUri: window.location.href })
    setBusy(true)
    setError('')
    try {
      await apiRequest(`/api/v1/memes/${memeId}/comments`, { method: 'POST', keycloak, body: JSON.stringify({ content: comment, parentId: replyParentId }) })
      setComment('')
      setReplyParentId(null)
      await queryClient.invalidateQueries({ queryKey: ['comments', memeId] })
      await invalidateMemeQueries(queryClient, memeId)
    } catch (requestError) { setError(requestError.message) }
    finally { setBusy(false) }
  }

  async function deleteMeme() {
    if (!window.confirm('Удалить этот мем и его комментарии?')) return
    try {
      await apiRequest(`/api/v1/memes/${memeId}`, { method: 'DELETE', keycloak })
      navigate('/', { replace: true })
      void invalidateMemeQueries(queryClient, memeId)
    } catch (requestError) { setError(requestError.message) }
  }

  if (memeQuery.isLoading) return <Loading />
  if (memeQuery.error) return <ErrorPanel error={memeQuery.error} onRetry={() => memeQuery.refetch()} />

  return (
    <>
      <Link to="/" className="back-link">← Вернуться в ленту</Link>
      <article className="detail-layout">
        <div className="detail-image-wrap"><img className="detail-image" src={imageUrl(meme.id)} alt={meme.title} /></div>
        <section className="detail-panel">
          <div className="detail-heading"><div><p className="eyebrow">МЕМ СООБЩЕСТВА</p><h1>{meme.title}</h1></div>{canDeleteMeme && <button className="button button-danger button-small" onClick={deleteMeme}>Удалить</button>}</div>
          <div className="detail-author"><span className="avatar">{(meme.authorUsername || '?').slice(0, 1).toUpperCase()}</span><div><strong>{meme.authorUsername}</strong><time>{formatDate(meme.createdAt)}</time></div></div>
          <div className="detail-stats"><button className={`like-button detail-like ${meme.isLiked ? 'is-liked' : ''}`} onClick={toggleLike}><span>{meme.isLiked ? '♥' : '♡'}</span>{meme.likeCount} нравится</button><span>▤ {meme.commentCount} комментариев</span></div>
          <section className="comments-section">
            <div className="section-title-row"><h2>Комментарии</h2><span className="count-badge">{meme.commentCount}</span></div>
            {commentsQuery.isLoading ? <p className="muted">Загружаем обсуждение…</p> : commentsQuery.error ? <ErrorPanel error={commentsQuery.error} onRetry={() => commentsQuery.refetch()} /> : commentsQuery.data?.length ? (
              <div className="comment-list">{commentsQuery.data.map((item) => <CommentItem key={item.id} comment={item} depth={0} auth={auth} keycloak={keycloak} onReply={(id) => { setReplyParentId(id); document.querySelector('.comment-input')?.focus() }} onDeleted={() => { queryClient.invalidateQueries({ queryKey: ['comments', memeId] }); invalidateMemeQueries(queryClient, memeId) }} />)}</div>
            ) : <p className="muted">Комментариев пока нет. Начните обсуждение!</p>}
            {replyParentId && <div className="reply-notice">Вы отвечаете на комментарий <button onClick={() => setReplyParentId(null)}>Отменить</button></div>}
            <form className="comment-form" onSubmit={submitComment}>
              <textarea className="comment-input" value={comment} onChange={(event) => setComment(event.target.value)} maxLength={2000} placeholder={auth.authenticated ? 'Напишите комментарий…' : 'Войдите, чтобы оставить комментарий'} required />
              {error && <p className="form-error">{error}</p>}
              <div className="comment-form-footer"><span>{comment.length}/2000</span><button className="button button-primary button-small" disabled={busy || !comment.trim()}>{busy ? 'Отправляем…' : 'Отправить'}</button></div>
            </form>
          </section>
        </section>
      </article>
    </>
  )
}

function CommentItem({ comment, depth, auth, keycloak, onReply, onDeleted }) {
  const [error, setError] = useState('')
  const [repliesExpanded, setRepliesExpanded] = useState(false)
  const isAdmin = keycloak.tokenParsed?.realm_access?.roles?.includes('admin') || false
  const canDelete = auth.authenticated && (isAdmin || comment.username === keycloak.tokenParsed?.preferred_username)
  const deleted = comment.content === 'Комментарий удалён'
  const hasReplies = comment.replies?.length > 0

  async function deleteComment() {
    if (!window.confirm('Удалить этот комментарий?')) return
    try {
      await apiRequest(`/api/v1/comments/${comment.id}`, { method: 'DELETE', keycloak })
      onDeleted()
    } catch (requestError) { setError(requestError.message) }
  }

  return (
    <div className={`comment ${depth ? 'comment-reply' : ''}`}>
      <div className="comment-avatar avatar avatar-small">{(comment.username || '?').slice(0, 1).toUpperCase()}</div>
      <div className="comment-body"><div className="comment-author"><strong>{comment.username}</strong><time>{formatDate(comment.createdAt)}</time></div><p className={deleted ? 'deleted-comment' : ''}>{comment.content}</p>
        <div className="comment-tools">{!deleted && auth.authenticated && depth < 4 && <button onClick={() => onReply(comment.id)}>Ответить</button>}{!deleted && canDelete && <button className="text-danger" onClick={deleteComment}>Удалить</button>}{hasReplies && <button type="button" aria-expanded={repliesExpanded} aria-controls={`comment-replies-${comment.id}`} onClick={() => setRepliesExpanded((expanded) => !expanded)}>{repliesExpanded ? 'Скрыть ответы' : `ЕЩЁ (${comment.replies.length})`}</button>}</div>
        {error && <p className="inline-error">{error}</p>}
        {hasReplies && repliesExpanded && <div className="comment-replies" id={`comment-replies-${comment.id}`}>{comment.replies.map((reply) => <CommentItem key={reply.id} comment={reply} depth={depth + 1} auth={auth} keycloak={keycloak} onReply={onReply} onDeleted={onDeleted} />)}</div>}
      </div>
    </div>
  )
}

function LoginPrompt({ keycloak }) {
  return <div className="login-prompt"><span className="prompt-heart">♡</span><h2>Войдите, чтобы продолжить</h2><p>Авторизуйтесь через MemeBoard, чтобы сохранять мемы и делиться своими.</p><button className="button button-primary" onClick={() => keycloak.login({ redirectUri: window.location.href })}>Войти через Keycloak</button></div>
}

function Pagination({ page, pageSize, totalCount, onChange }) {
  const pageCount = Math.ceil(totalCount / pageSize)
  return <div className="pagination"><button className="button button-quiet" disabled={page <= 1} onClick={() => onChange(page - 1)}>← Назад</button><span>Страница <strong>{page}</strong> из {pageCount}</span><button className="button button-quiet" disabled={page >= pageCount} onClick={() => onChange(page + 1)}>Вперёд →</button></div>
}

function Loading() { return <div className="loading-state"><span className="spinner" />Загружаем мемы…</div> }

function ErrorPanel({ error, onRetry }) {
  return <div className="error-panel"><strong>Не удалось загрузить данные</strong><p>{error.message}</p>{onRetry && <button className="button button-quiet button-small" onClick={onRetry}>Повторить</button>}</div>
}

function EmptyState({ title, text, action }) {
  return <div className="empty-state"><span className="empty-icon">✳</span><h2>{title}</h2><p>{text}</p>{action}</div>
}

function imageUrl(id) { return `${API_BASE_URL}/api/v1/memes/${id}/image` }

function formatDate(value) {
  return new Intl.DateTimeFormat('ru-RU', { day: 'numeric', month: 'short', year: 'numeric' }).format(new Date(value))
}

async function invalidateMemeQueries(queryClient, memeId) {
  await Promise.all([
    queryClient.invalidateQueries({ queryKey: ['feed'] }),
    queryClient.invalidateQueries({ queryKey: ['likes'] }),
    queryClient.invalidateQueries({ queryKey: ['myMemes'] }),
    queryClient.invalidateQueries({ queryKey: ['meme', memeId] }),
  ])
}

export default App