import { useState } from "react";
import { useDispatch, useSelector } from "react-redux";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { KeyRound, Loader2, LogOut, Users } from "lucide-react";
import { endSession } from "@/services/authSession";
import { extractUserMessage } from "@/services/errorCodes";
import { fileService } from "@/services/fileService";
import { compressImage } from "@/services/imageCompression";
import { userService } from "@/services/userService";
import { setUser } from "@/stores/authSlice";
import type { RootState } from "@/stores";
import { DTO_LIMITS } from "@/lib/dtoValidation";
import { formatLocalDate } from "@/lib/dateTime";
import { toast } from "@/lib/toast";
import { Badge, ErrorNote, Field, Loading, Panel, TextField } from "@/components/school/kit";
import { SubmitForm } from "@/components/auth/AuthCard";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import { Button } from "@/components/ui/button";

/** 本校成员资料。登录标识、密码与第三方账号属于平台账号，在账号页管理。 */
export default function ProfilePage() {
  const { t, i18n } = useTranslation();
  const user = useSelector((state: RootState) => state.auth.user);
  const school = useSelector((state: RootState) => state.school.info?.name);
  const [editing, setEditing] = useState(false);
  if (!user) return <Loading />;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <Panel>
        <div className="flex items-start gap-4">
          <Avatar className="size-20">
            <AvatarImage src={user.avatar} alt={user.name} />
            <AvatarFallback className="text-xl">{user.name.slice(0, 2).toUpperCase()}</AvatarFallback>
          </Avatar>
          <div className="min-w-0 flex-1 space-y-1">
            <h1 className="flex flex-wrap items-center gap-2 text-2xl font-semibold">{user.name}
              {user.role !== "User" && <Badge tone="good">{t(user.role === "Admin" ? "admin.topbar.admin" : "school.moderator")}</Badge>}
            </h1>
            <p className="text-sm text-muted-foreground">{school}{user.createdAt && ` · ${t("profile.joined_at")} ${formatLocalDate(user.createdAt, i18n.resolvedLanguage)}`}</p>
            <p className="whitespace-pre-wrap break-words pt-2 text-sm">{user.info || t("profile.public_bio_empty")}</p>
          </div>
        </div>
        {!editing && (
          <div className="flex flex-wrap gap-2">
            <Button type="button" onClick={() => setEditing(true)}>{t("profile.edit_profile")}</Button>
            <Button variant="outline" render={<Link to={`/user/${user.id}`}>{t("profile.view_public_profile")}</Link>} />
          </div>
        )}
        {editing && <ProfileForm onClose={() => setEditing(false)} />}
      </Panel>
      <nav className="divide-y divide-border/50 rounded-3xl border border-border/50 bg-card text-sm font-medium">
        <Link to="/following" className="flex items-center gap-3 p-4 hover:bg-muted/50"><Users size={18} />{t("profile.follow_block")}</Link>
        <Link to="/account" className="flex items-center gap-3 p-4 hover:bg-muted/50"><KeyRound size={18} />{t("school.account_area")}</Link>
        <button type="button" onClick={endSession} className="flex w-full items-center gap-3 p-4 text-destructive hover:bg-muted/50"><LogOut size={18} />{t("profile.logout")}</button>
      </nav>
    </div>
  );
}

function ProfileForm({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const dispatch = useDispatch();
  const user = useSelector((state: RootState) => state.auth.user)!;
  const [name, setName] = useState(user.name);
  const [info, setInfo] = useState(user.info ?? "");
  /** null 表示保留原头像。 */
  const [avatar, setAvatar] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);
  const [error, setError] = useState("");

  const upload = async (file: File) => {
    setUploading(true);
    setError("");
    try {
      const compressed = await compressImage(file, { quality: 0.85, maxWidth: 512, maxHeight: 512 });
      setAvatar((await fileService.uploadImage(compressed)).data);
    } catch (failure) {
      setError(extractUserMessage(failure, t("validation.avatar_upload_failed")));
    }
    setUploading(false);
  };

  const save = async () => {
    setError("");
    try {
      dispatch(setUser((await userService.updateProfile({ name: name.trim(), info, avatar })).data));
      toast.success(t("profile.success_update"));
      onClose();
    } catch (failure) {
      setError(extractUserMessage(failure));
    }
  };

  return (
    <SubmitForm onSubmit={save}>
      {(busy) => (
        <>
          <div className="flex flex-wrap items-center gap-3">
            <label className="inline-flex h-9 cursor-pointer items-center rounded-xl border border-border px-4 text-sm font-medium hover:bg-muted">
              {uploading ? <Loader2 className="animate-spin" size={16} /> : t("school.change_avatar")}
              <input type="file" accept="image/jpeg,image/png,image/webp,image/gif" className="hidden" disabled={uploading}
                onChange={(event) => { const file = event.target.files?.[0]; if (file) void upload(file); event.target.value = ""; }} />
            </label>
            {(avatar || user.avatar) && avatar !== "" && <Button type="button" variant="ghost" onClick={() => setAvatar("")}>{t("school.remove_avatar")}</Button>}
            {avatar && <span className="text-xs text-muted-foreground">{t("school.avatar_ready")}</span>}
          </div>
          <Field label={t("auth.display_name")} value={name} onChange={setName} maxLength={DTO_LIMITS.userNameMax} required />
          <TextField label={t("profile.info")} value={info} onChange={setInfo} maxLength={DTO_LIMITS.userInfoMax} />
          <ErrorNote error={error} />
          <div className="flex gap-2">
            <Button type="submit" disabled={busy || uploading || !name.trim()}>{t("profile.save_changes")}</Button>
            <Button type="button" variant="outline" disabled={busy} onClick={onClose}>{t("profile.cancel")}</Button>
          </div>
        </>
      )}
    </SubmitForm>
  );
}
