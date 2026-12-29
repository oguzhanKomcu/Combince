# Combince API Dokümantasyonu

Combince projesi modüler monolith mimarisiyle geliştirilmiş Restful API servislerini içerir.

- **Base URL (Local API):** `http://localhost:5041`
- **Gateway Base URL:** `http://localhost:5018`
- **Swagger UI:** `http://localhost:5041/swagger/index.html`
- **OpenAPI Spec JSON:** `http://localhost:5041/swagger/v1/swagger.json`

---

## 🔑 1. Authentication & Session (`Auth`)

### **POST** `/api/Auth/refresh-token`
Access token süresi dolduğunda yeni bir Access Token ve Refresh Token çifti üretir.

- **Headers:** `Content-Type: application/json`
- **Request Body:**
```json
{
  "refreshToken": "string"
}
```
- **Response (200 OK):**
```json
{
  "success": true,
  "data": {
    "accessToken": "eyJhbGciOi...",
    "refreshToken": "d8f7e2a0..."
  }
}
```

---

## 👤 2. User Management (`Users`)

### **POST** `/api/Users/register`
Yeni kullanıcı kaydı oluşturur.

- **Request Body:**
```json
{
  "email": "user@example.com",
  "username": "johndoe",
  "password": "Password123!",
  "fullName": "John Doe"
}
```

### **POST** `/api/Users/login`
Kullanıcı girişi yapar ve JWT token döndürür.

- **Request Body:**
```json
{
  "email": "user@example.com",
  "password": "Password123!"
}
```

### **POST** `/api/Users/logout`
Mevcut oturumu kapatır ve token'ı karalisteye (blacklist) alır.
- **Headers:** `Authorization: Bearer <JWT>`

### **POST** `/api/Users/update-password`
Kullanıcı şifresini günceller.
- **Headers:** `Authorization: Bearer <JWT>`

### **GET** `/api/Users/profile`
Giriş yapmış kullanıcının profil bilgilerini getirir.
- **Headers:** `Authorization: Bearer <JWT>`

### **PUT** `/api/Users/profile`
Kullanıcı profil bilgilerini (biyo, profil resmi, ad soyad) günceller.
- **Headers:** `Authorization: Bearer <JWT>`

---

## 📝 3. Posts & Media (`Posts`)

### **POST** `/api/posts`
Yeni bir gönderi (kombin/post) oluşturur ve medya dosyası yükler.
- **Headers:** `Content-Type: multipart/form-data`, `Authorization: Bearer <JWT>`
- **Form Data:**
  - `Title`: string
  - `Description`: string
  - `Image`: File (JPG/PNG)

### **GET** `/api/posts/feed`
Cursor-based sayfalamalı ana akış (feed) gönderilerini getirir.
- **Query Params:**
  - `cursor`: string (Opsiyonel, sonraki sayfa cursor'ı)
  - `pageSize`: int (Varsayılan: 10)
  - `tag`: string (Opsiyonel, sadece bu etiketi taşıyan gönderiler)

### **GET** `/api/Posts/hashtags`
Gündemdeki / en çok kullanılan etiketler.
- **Query Params:** `sort` (0 = gündem, son 7 gün; 1 = tüm zamanlar), `audience` (opsiyonel), `limit`

### **GET** `/api/Posts/leaderboard`
Günün / haftanın / ayın en iyi gönderileri (Türkiye saatiyle takvim dönemi).
- **Query Params:** `period` (0 = bugün, 1 = bu hafta, 2 = bu ay), `audience` (opsiyonel), `limit` (en fazla 50)
- **Kural:** Bayes ortalaması `(v·R + 5·5.5)/(v+5)`, en az 2 oy. Sabitler `BusinessRules.Leaderboard` içinde.
- **Yanıt:** `period`, `periodStart`, `resetsAt`, `minVotes`, `entries[{ rank, score, post }]`

### **GET** `/api/Posts/themes/current`
Bu haftanın teması. Katılmak için hafta bitmeden gönderiye temanın etiketi eklenir.
- **Yanıt:** `key` (uygulamadaki çeviri anahtarı), `tag`, `weekStart`, `endsAt`, `minVotes`, `entryCount`, `myEntryCount`, `entries[{ rank, score, post }]` (sıralamayla aynı kural), `lastWeek` (geçen haftanın sonucu)
- Temalar `WeeklyThemeCatalog` listesinden haftaya göre sırayla döner. Biten hafta arka planda (10 dk’da bir) ya da bu istek geldiğinde kapanır; sonuç `posts.ThemeResults` tablosuna bir kez yazılır.

### **GET** `/api/Posts/themes/badges/{userId}`
Kullanıcının kazandığı haftalık tema rozetleri, en yeni önce.
- **Yanıt:** `[{ key, tag, weekStart, entryCount, winnerPostId, winnerUserId, winnerUsername, winnerThumbnailUrl, winnerAverage, winnerVotes }]`

---

## 💬 4. Post Comments (`PostComments`)

### **POST** `/api/posts/{postId}/comments`
Gönderiye yeni bir yorum ekler.
- **Headers:** `Authorization: Bearer <JWT>`
- **Request Body:**
```json
{
  "content": "Harika bir kombin!"
}
```

### **GET** `/api/posts/{postId}/comments`
Bir gönderinin yorumlarını listeler.

### **PUT** `/api/comments/{commentId}`
Yorum metnini günceller.

### **DELETE** `/api/comments/{commentId}`
Yorumu siler.

---

## ⭐ 5. Ratings (`Ratings`)

### **POST** `/api/ratings/rate-post`
Bir gönderiyi puanlar (1-5 arası derece).
- **Headers:** `Authorization: Bearer <JWT>`
- **Request Body:**
```json
{
  "postId": "guid",
  "score": 5
}
```

---

## 👥 6. Social & Network (`Follows` & `SavedPosts`)

### **POST** `/api/social/follows`
Bir kullanıcıyı takip eder.
- **Request Body:**
```json
{
  "targetUserId": "guid"
}
```

### **DELETE** `/api/social/follows/{targetUserId}`
Kullanıcı takibini bırakır.

### **GET** `/api/social/follows/followers`
Takipçileri listeler.

### **GET** `/api/social/follows/following`
Takip edilen kullanıcıları listeler.

### **POST** `/api/social/saved-posts/{postId}`
Gönderiyi favorilere / kaydedilenlere ekler.

### **DELETE** `/api/social/saved-posts/{postId}`
Gönderiyi kaydedilenlerden çıkarır.

### **GET** `/api/social/saved-posts`
Kaydedilen tüm gönderileri listeler.

---

## 💬 7. Post Comments, Replies & Likes (`PostComments`)

### **POST** `/api/posts/{postId}/comments`
Belirtilen gönderiye yeni bir ana yorum veya mevcut yoruma bir alt yanıt (reply) ekler.
- **Request Body:**
```json
{
  "userId": "guid",
  "content": "Çok güzel bir kombin!",
  "parentCommentId": null // Ana yorum ise null veya omit edin, yanıtsa üst yorumun guid'i
}
```

### **GET** `/api/posts/{postId}/comments`
Gönderiye ait tüm ana yorumları (`parentCommentId == null`) ters kronolojik sırayla, sayfalama, `likeCount` ve `replyCount` bilgileriyle listeler.
- **Query Params:** `pageNumber=1&pageSize=10`

### **GET** `/api/posts/{postId}/comments/{commentId}/replies`
Belirtilen bir yoruma gelen alt yanıtları (replies) kronolojik sırayla listeler.
- **Query Params:** `pageNumber=1&pageSize=10`

### **POST** `/api/posts/{postId}/comments/{commentId}/likes`
Yorumu beğenir (daha önce beğenip geri çekilmişse tekrar aktife alır).
- **Request Body:**
```json
{
  "userId": "guid"
}
```

### **DELETE** `/api/posts/{postId}/comments/{commentId}/likes`
Yorum beğenisini kaldırır (soft delete).
- **Query Params:** `userId=guid`

### **DELETE** `/api/posts/{postId}/comments/{commentId}`
Yorumu pasife çeker (soft delete). Yoruma ait alt yanıtlar ve tüm beğeniler zincirleme olarak pasife alınır.
- **Query Params:** `userId=guid`

---

## 🗑️ 8. Post Soft Deletion (`Posts`)

### **DELETE** `/api/posts/{postId}`
Gönderiyi soft delete ile pasife çeker. Arka planda MassTransit event bus üzerinden:
- Posta ait tüm yorumlar ve yorum beğenileri,
- Posta ait tüm oylar (ratings),
- Postu kaydeden kullanıcıların kayıtları (`SavedPosts`),
otomatik olarak pasife çekilir.
- **Headers:** `Authorization: Bearer <JWT>`


---

## 🛡️ 9. Moderation (`Posts`)

**Text filter.** Post descriptions, tags, comments, usernames, full names and bios are checked for profanity, slurs and sexual terms in Turkish and English. The check also catches evasions: digits (`s1kt1r`), repeated letters, letters split by dots or spaces, and invisible characters. A blocked text returns **400** with `"Code": "CONTENT_BLOCKED"`. The server message is in Turkish, so the app should show its own translation.

**Media check.** Uploads pass through `IMediaModerator` before the post is saved. The provider is a local nudity model (Falconsai/nsfw_image_detection, int8 ONNX, settings under `MediaModeration`). It scores the image; for a video it scores the poster plus 3 frames from 20–80% of the clip, and the highest score counts.
- Score ≥ `BlockThreshold` (0.9): **422** with `"code": "MEDIA_BLOCKED"`; the files are deleted.
- Score ≥ `ReviewThreshold` (0.6): the post is published, and an automatic report (reporter `00000000-0000-0000-0000-000000000000`, reason Nudity, note `Otomatik denetim: nsfw=…`) puts it in the moderation queue.
- If the model file is missing or fails, uploads are allowed and the error is logged.

### **POST** `/api/posts/{postId}/report`
- **Auth:** required. The reporter is taken from the JWT.
- **Body:** `{ "reason": 0-5, "note": "optional, max 500" }`
  - Reasons: 0 = Spam, 1 = Nudity/sexual, 2 = Violence, 3 = Harassment, 4 = Hate speech, 5 = Other.
- **Response:** `{ "success": true, "message": "..." }`. Repeating a report is harmless.
- **Errors:**
  - 400 when reporting your own post or sending an invalid reason.
  - 404 when the post does not exist.
- **Auto-hide:** once 3 different users have pending reports on a post (`BusinessRules.Moderation.AutoHideReports`), the post is hidden from everyone until a moderator decides. Hidden posts do not appear in feeds, tags or leaderboards, and cannot be rated or commented on.

### **GET** `/api/moderation/reports?page=1&pageSize=20`
- **Auth:** moderator only. Moderators are the user ids listed in `Moderation:AdminUserIds`; everyone else gets 403.
- Returns posts with pending reports, most-reported first. Each entry has `reportCount`, `reasons[]`, `notes[]`, `isHidden` and media URLs.

### **POST** `/api/moderation/posts/{postId}/resolve`
- **Auth:** moderator only.
- **Body:** `{ "decision": 0 }` keeps the post: it is unhidden and its pending reports are closed. `{ "decision": 1 }` removes the post with the same soft delete as a normal deletion.
