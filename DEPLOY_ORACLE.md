# Деплой Foodify на Oracle Cloud Always Free (24/7, без засыпания и с авто-HTTPS)

Эта инструкция позволит запустить **Foodify + PostgreSQL + автоматический HTTPS (Caddy)** на бесплатном сервере **Oracle Cloud Always Free** — без экрана ожидания Render и с мгновенным открытием по ссылке из LinkedIn.

---

## Шаг 1. Создайте бесплатный сервер в Oracle Cloud

1. Зарегистрируйтесь на https://cloud.oracle.com (понадобится карта для верификации; при выборе **Always Free** списаний не будет).
2. Перейдите в **Compute → Instances → Create instance**:
   - **Name:** `foodify-server`
   - **Image:** `Canonical Ubuntu 24.04` (или `22.04`)
   - **Shape (бесплатный Always Free):**
     - Лучший выбор: **Ampere (`VM.Standard.A1.Flex`)** — выберите **2 OCPU и 12 GB RAM** (бесплатный лимит — до 4 OCPU и 24 GB RAM!).
     - Если в регионе временно нет свободных слотов Ampere (`Out of host capacity`), можно выбрать **AMD (`VM.Standard.E2.1.Micro`, Always Free)** — 1 GB RAM + swap тоже хватит, но Ampere заметно быстрее и мощнее.
   - **SSH keys:** нажмите **Save private key** (сохраните `.key` файл на компьютер — он понадобится для входа по SSH).
3. Нажмите **Create** и дождитесь статуса **Running**. Скопируйте **Public IP address** сервера (например, `130.61.12.34`).

---

## Шаг 2. Откройте порты 80 и 443 в панели Oracle Cloud

1. На странице вашего инстанса нажмите на ссылку **Subnet** (в разделе *Primary VNIC*).
2. Откройте **Default Security List**.
3. Нажмите **Add Ingress Rules** и добавьте два правила:
   - **Правило 1 (HTTP):** Source CIDR `0.0.0.0/0`, IP Protocol `TCP`, Destination Port Range `80`
   - **Правило 2 (HTTPS):** Source CIDR `0.0.0.0/0`, IP Protocol `TCP`, Destination Port Range `443`

---

## Шаг 3. Настройте бесплатный домен (для красивого HTTPS)

Чтобы браузеры и LinkedIn открывали сайт по `https://` с зелёным замочком, нужен домен, указывающий на Public IP вашего сервера. Два полностью бесплатных варианта:

- **Вариант А (красивый короткий адрес — рекомендую для LinkedIn):**
  1. Зайдите на https://www.duckdns.org (вход через GitHub).
  2. Создайте бесплатный поддомен, например `foodify-app` → получите `foodify-app.duckdns.org`.
  3. Впишите в поле **current ip** Public IP вашего сервера Oracle и нажмите **update ip**.
- **Вариант Б (за 0 секунд, без регистрации):**
  Используйте `foodify.<IP-ЧЕРЕЗ-ДЕФИС>.sslip.io` — например, для IP `130.61.12.34` домен будет `foodify.130-61-12-34.sslip.io`. Он автоматически резолвится на ваш сервер, и Caddy сразу выпустит для него SSL-сертификат Let's Encrypt.

---

## Шаг 4. Подключитесь по SSH и запустите Foodify

Откройте PowerShell на Windows и подключитесь к серверу (подставьте путь к вашему `.key` файлу и IP сервера):

```powershell
ssh -i "C:\путь\к\ssh-key.key" ubuntu@ВАШ_PUBLIC_IP
```

На сервере выполните по очереди:

```bash
# 1. Клонируем ваш репозиторий
git clone https://github.com/sla1derrr/RecipeSite.git
cd RecipeSite

# 2. Устанавливаем Docker и открываем порты 80/443 в Ubuntu iptables
chmod +x deploy/oracle-setup.sh
./deploy/oracle-setup.sh
newgrp docker

# 3. Создаём файл настроек .env
cp .env.example .env
nano .env
```

Внутри `.env` укажите ваш домен (например, `SITE_DOMAIN=foodify-app.duckdns.org`) и надёжный пароль в `POSTGRES_PASSWORD`. Сохраните (`Ctrl + O`, `Enter`, `Ctrl + X`).

Запускаем весь стек одной командой:

```bash
docker compose up -d --build
```

Через 1–2 минуты сборка завершится, Caddy автоматически получит SSL-сертификат Let's Encrypt, и ваш сайт откроется по адресу **`https://ваш-домен`**!

Проверить состояние контейнеров:
```bash
docker compose ps
docker compose logs -f web
```

---

## Как обновлять сайт в будущем

Когда вы запушите новые изменения на GitHub, на сервере достаточно выполнить 2 команды:

```bash
cd ~/RecipeSite
git pull && docker compose up -d --build
```

База данных PostgreSQL (`pg_data`), аватарки (`avatars_data`) и SSL-сертификаты (`caddy_data`) хранятся в Docker-томах и при обновлениях не удаляются.

---

## Не забудьте обновить ссылку в LinkedIn

Когда сайт откроется по новому `https://...` адресу:
1. Зайдите в **LinkedIn → Редактировать проект → Multimedia** и замените старую ссылку Render на новый адрес.
2. Прогоните новый URL через https://www.linkedin.com/post-inspector/, чтобы LinkedIn сразу подтянул новый терракотовый логотип Foodify.
