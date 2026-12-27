import { useState } from "react"
import { useSelector } from "react-redux"
import type { RootState } from "../../stores"
import { schoolService } from "../../services/schoolService"
import { useLoad } from "../../hooks/useLoad"
import { ActionDialog, Empty, ErrorNote, Field, Loading } from "../../components/school/kit"
import { SubmitForm } from "../../components/auth/AuthCard"
import { Button } from "../../components/ui/button"

export default function AdminWordsPage() {
  const isAdmin = useSelector((state: RootState) => state.auth.user?.role === "Admin")
  const { data, error, loading, reload } = useLoad("words", schoolService.sensitiveWords)
  const [word, setWord] = useState("")
  const [failure, setFailure] = useState<unknown>(null)
  const add = async () => {
    setFailure(null)
    try {
      await schoolService.addSensitiveWord(word.trim())
      setWord("")
      reload()
    } catch (e) {
      setFailure(e)
    }
  }
  return (
    <div className="space-y-6">
      <h1 className="text-3xl font-bold tracking-tight">敏感词</h1>
      {isAdmin && (
        <SubmitForm onSubmit={add} className="flex items-end gap-3">
          {(busy) => <><div className="flex-1"><Field label="新增敏感词" value={word} onChange={setWord} maxLength={64} required /></div><Button type="submit" className="h-11" disabled={busy || !word.trim()}>添加</Button></>}
        </SubmitForm>
      )}
      <ErrorNote error={failure ?? error} onRetry={error ? reload : undefined} />
      {loading && <Loading />}
      {data?.length === 0 && <Empty>本校尚未设置敏感词</Empty>}
      <ul className="flex flex-wrap gap-2">
        {data?.map((item) => (
          <li key={item.id} className="flex items-center gap-2 rounded-2xl border border-border/50 bg-card py-1 pl-3 pr-1 text-sm">
            {item.word}
            {isAdmin && <ActionDialog trigger="删除" title={`删除“${item.word}”`} reason={false} onConfirm={async () => { await schoolService.deleteSensitiveWord(item.id); reload() }} />}
          </li>
        ))}
      </ul>
    </div>
  )
}
