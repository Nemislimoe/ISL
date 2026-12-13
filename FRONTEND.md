# ISL API: посібник для фронтенд-розробника

## 1. Що це

ISL — маркетплейс вживаних речей. Кожен користувач може бути і **покупцем**, і **продавцем**. Цей документ пояснює, як інтерфейсу (UI українською) працювати з бекендом. Запуск бекенду описано в `README.md`.

- Адреса API: `http://localhost:5014`
- Усі запити та точні поля можна переглянути й спробувати в Scalar: `http://localhost:5014/scalar`
- Браузерні запити дозволені з `http://localhost:5173` і `http://localhost:3000`.

## 2. Загальні правила

- Запити й відповіді у форматі JSON, назви полів у `camelCase`. Виняток: фото надсилаються як `multipart/form-data`, поле `file`.
- `id` — це GUID (рядок), крім `categoryId` (число).
- Дати в UTC, формат ISO 8601. Показуйте їх у місцевому часі.
- Значення списків (enum) передаються словами, наприклад `"Used"`.
- Адреси фото приходять відносними (`/uploads/...`): додайте перед ними адресу API.
- Списки з поділом на сторінки мають параметри `page` (з 1) та `pageSize` (не більше 50) і повертають `items`, `total`, `page`, `pageSize`.
- У `PUT` надсилайте **всі** поля: вони замінюються повністю.

## 3. Помилки

Формат `application/problem+json`. Користувачу показуйте тексти з масиву `errors`:

```json
{ "status": 400, "title": "Bad Request", "errors": ["Паролі не збігаються."] }
```

Масив може бути порожнім (типово для `401` і `404`), тоді покажіть власний текст. Деякі технічні повідомлення (неправильний формат JSON, вимоги до пароля) можуть бути англійською.

| Код | Значення | Що робити в UI |
|---|---|---|
| 400 | неправильні дані | показати `errors` |
| 401 | немає дійсного токена | оновити токен або відкрити вхід |
| 404 | не знайдено (або це чуже) | сторінка «Не знайдено» |
| 409 | стан уже змінився | показати `errors` і перезавантажити дані |
| 413 | завеликий запит чи файл | попросити зменшити |
| 429 | забагато спроб | зачекати хвилину |
| 500 | збій сервера | «Спробуйте пізніше» |

## 4. Реєстрація та вхід

Усі запити цього розділу — `POST`. Разом вони обмежені 10 запитами за хвилину з однієї IP-адреси.

| Адреса | Тіло | Успіх |
|---|---|---|
| `/api/auth/register` | `firstName, lastName, email, phone, password, confirmPassword, acceptTerms` | `{ userId }` |
| `/api/auth/confirm-email` | `email, code` | `{ userId }` |
| `/api/auth/resend-code` | `email` | порожньо |
| `/api/auth/login` | `login, password, rememberMe` | `{ accessToken, refreshToken }` |
| `/api/auth/refresh` | `refreshToken` | нова пара токенів |
| `/api/auth/logout` | `refreshToken` | порожньо |

- Пароль: щонайменше 8 символів, є велика літера та цифра. Телефон — український.
- Після реєстрації треба ввести 6-значний код (діє 10 хвилин, 5 спроб). Повторно надіслати можна раз на хвилину. Якщо пошту на сервері не налаштовано, код друкується в консолі API.
- `login` — email або телефон. Після кількох невдалих спроб вхід тимчасово блокується.
- До приватних запитів додавайте заголовок `Authorization: Bearer <accessToken>`.

**Токени.** `accessToken` діє 15 хвилин. Отримавши `401`, викличте `refresh`, збережіть **обидва** нові токени та повторіть запит. `refreshToken` одноразовий: не запускайте кілька оновлень паралельно. Повторне використання старого токена завершує всі сеанси. Без `rememberMe` сеанс триває 1 день, з ним 30 днів. Якщо `refresh` повернув помилку, відкрийте сторінку входу.

**Забули пароль.** Два кроки, обидва `POST`:

| Адреса | Тіло | Успіх |
|---|---|---|
| `/api/auth/forgot-password` | `email` | `200`, порожньо |
| `/api/auth/reset-password` | `email, code, newPassword, confirmNewPassword` | `204` |

- Відповідь на перший запит однакова, чи зареєстрований email, чи ні. Покажіть: «Якщо такий акаунт є, ми надіслали код».
- Код із 6 цифр діє 10 хвилин, 5 спроб. Новий можна запросити раз на хвилину, діє лише останній.
- Після зміни пароля відкрийте сторінку входу: всі сеанси завершуються (вже виданий `accessToken` діє до 15 хвилин).

## 5. Значення списків

| Поле | Значення → що показати |
|---|---|
| `condition` | `New` Нове · `Used` Вживане |
| Статус оголошення | `Draft` Чернетка · `Published` Активне · `Reserved` Зарезервоване · `Sold` Продане · `Archived` Деактивоване |
| Статус замовлення | `Placed` Оформлене · `Shipped` Відправлене · `InTransit` У дорозі · `Delivered` Отримане · `Cancelled` Скасоване |
| `paymentStatus` | `Pending` Не оплачено · `Paid` Оплачено · `Refunded` Повернено |
| `paymentMethod` | `Card` Картка · `SafeDeal` Безпечна угода · `CashOnDelivery` Післяплата |
| `deliveryMethod` | `Branch` Відділення · `Courier` Кур'єр · `Meetup` Зустріч |
| Причина скасування | `ChangedMind` Передумав · `FoundCheaper` Знайшов дешевше · `OrderedByMistake` Помилкове замовлення · `TooLong` Задовго чекати · `Other` Інше · `SellerDeleted` Продавець видалив акаунт (ставить лише система) |

## 6. Публічні сторінки (вхід не потрібен)

| Запит `GET` | Що повертає |
|---|---|
| `/api/categories` | дерево категорій (`id, name, children`) |
| `/api/listings` | каталог |
| `/api/listings/category-counts?search=` | кількість оголошень за категоріями |
| `/api/listings/{id}` | оголошення з продавцем і фото |
| `/api/listings/{id}/similar` | схожі оголошення |
| `/api/sellers` | продавці (`search`, `sort`: `New`, `Listings`) |
| `/api/users/{id}` | профіль продавця |
| `/api/users/{id}/listings` | його оголошення |
| `/api/sellers/{id}/reviews` | відгуки про нього |

Фільтри каталогу: `search, categoryId, priceFrom, priceTo, condition, city, delivery, safeDeal, sort, page, pageSize`. `sort`: `Relevance` (спочатку нові), `PriceAsc`, `PriceDesc`. Місто порівнюється повністю, а не за частиною назви.

Поле `isFavorite` заповнюється, якщо надіслано токен. Телефон продавця: `GET /api/listings/{id}/phone` (**потрібен вхід**); `404` означає, що телефон прихований або оголошення недоступне.

Далі всі запити потребують входу.

## 7. Профіль і адреси

| Запит | Дія |
|---|---|
| `GET /api/me` | мій профіль |
| `PUT /api/me` | `firstName, lastName, city, about, showPhone, showLastSeen` |
| `POST /api/me/avatar` | фото профілю, до 5 МБ |
| `DELETE /api/me/avatar` | прибрати фото |
| `POST /api/me/change-password` | `currentPassword, newPassword, confirmNewPassword`; після цього треба увійти знову |
| `POST /api/me/delete` | `{ password }` — видалення акаунта |
| `GET, POST /api/me/addresses` | список, створення |
| `PUT, DELETE /api/me/addresses/{id}` | зміна, видалення |

- Адреса: `name, method, city, details, recipientName, phone, isPrimary`. `method` лише `Branch` або `Courier`, телефон `+380XXXXXXXXX`, не більше 10 адрес.
- Акаунт не можна видалити, поки є активні замовлення (`409`).

## 8. Мої оголошення

| Запит | Дія |
|---|---|
| `GET /api/me/listings?tab=` | `Active`, `Inactive`, `Sold`; є `search` |
| `POST /api/me/listings` | створити чернетку |
| `GET, PUT /api/me/listings/{id}` | переглянути, змінити |
| `POST /api/me/listings/{id}/images` | додати фото (JPEG, PNG, WebP; до 10 МБ; до 10 штук) |
| `DELETE /api/me/listings/{id}/images/{imageId}` | видалити фото |
| `POST /api/me/listings/{id}/publish` | опублікувати чернетку |
| `POST /api/me/listings/{id}/deactivate` | зняти з продажу |
| `POST /api/me/listings/{id}/activate` | повернути в продаж |

Поля: `categoryId, title, description, condition, price, isNegotiable, acceptsExchange, city, deliveryAvailable, safeDealAvailable, attributes`.

- Порядок: створити чернетку → додати фото → опублікувати.
- `categoryId` — лише категорія без підкатегорій.
- Назва до 70 символів, опис до 4000. `attributes` — пари «назва: значення», до 20.
- Для публікації потрібні назва, стан, місто, щонайменше одне фото та ціна або `isNegotiable: true`.
- «Договірна» означає `price: null`. Порожнє `city` береться з профілю.
- Редагувати можна лише `Draft` і `Published`.

## 9. Обране та кошик

| Запит | Дія |
|---|---|
| `GET /api/me/favorites` | обране |
| `PUT, DELETE /api/me/favorites/{listingId}` | додати, прибрати |
| `GET /api/me/cart` | кошик |
| `PUT, DELETE /api/me/cart/{listingId}` | додати, прибрати |

Власне оголошення додати не можна. У кошику `isAvailable: false` означає, що річ уже не можна замовити.

## 10. Покупки

`POST /api/orders/checkout`:

```json
{
  "cartItemIds": ["..."],
  "deliveryMethod": "Branch",
  "paymentMethod": "Card",
  "contactFirstName": "Іван",
  "contactLastName": "Петренко",
  "contactPhone": "+380501234567",
  "contactEmail": "ivan@example.com",
  "city": "Київ",
  "details": "Відділення №1",
  "acceptTerms": true
}
```

- `cartItemIds` — це поле `id` з кошика, **не** `listingId`.
- Відповідь — **список**: окреме замовлення на кожного продавця.
- Для `Meetup` поля `city` та `details` не потрібні.
- Не можна замовити договірний товар; доставка та `SafeDeal` залежать від `deliveryAvailable` і `safeDealAvailable`.

| Запит | Дія | Коли показувати кнопку |
|---|---|---|
| `GET /api/orders?tab=` | `All`, `Active`, `Completed`, `Cancelled` | |
| `GET /api/orders/{id}` | деталі | |
| `POST .../{id}/pay` | оплата (імітація, дані картки не потрібні) | `Placed`, `Pending`, не післяплата |
| `POST .../{id}/cancel` | `{ reason, comment }` | `Placed` |
| `POST .../{id}/confirm` | «Отримав» | `Shipped` чи `InTransit`; для зустрічі й `Placed`. Крім післяплати, має бути оплачено |
| `POST .../{id}/review` | `{ rating, comment }` | `canReview: true` |

Відгук: оцінка 1–5, текст до 1000 символів, без редагування.

## 11. Продажі

| Запит | Дія |
|---|---|
| `GET /api/me/sales?tab=` | мої продажі |
| `GET /api/me/sales/stats` | дохід і кількість за поточний місяць, середній чек, скільки очікують відправлення |
| `GET /api/me/sales/{id}` | деталі з контактами покупця |
| `POST /api/me/sales/{id}/ship` | `{ trackingNumber }` — 8–30 латинських літер і цифр |
| `POST /api/me/sales/{id}/in-transit` | передано перевізнику |

- Неоплачені замовлення `Card` і `SafeDeal` продавець **не бачить**.
- Кнопка «Відправити»: статус `Placed` і не зустріч. «У дорозі»: статус `Shipped`.
- ТТН після відправлення не змінюється.
