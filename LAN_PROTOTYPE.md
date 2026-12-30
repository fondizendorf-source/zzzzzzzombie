# ZombieWaves LAN Prototype

Отдельный проект/ветка (`lan-coop`) для проверки LAN-мультиплеера:
**Windows exe — хост** (HTTP-сервер раздаёт WebGL-клиент + WebSocket-сервер),
**браузерные клиенты** подключаются по локальной сети.

Основная игра (`main` / gh-pages) не затрагивается.

## Что уже есть в прототипе

- Пустая сцена с кубом-игроком (`Assets/LAN/Scenes/LanPrototype.unity`).
- `LanBootstrap` — общий рантайм: камера, свет, пол, куб игрока, HUD, движение (WASD/стрелки, на клиенте ещё зажатие экрана/мыши).
- `LanHostServer` — HTTP-сервер (раздаёт WebGL-клиент и `/status`) + WebSocket-сервер (`/ws`, текст).
- `LanWebSocket.jslib` — WebSocket-мост для WebGL-клиента.
- `LanBuild` — Editor-скрипт сборки WebGL-клиента и Windows-хоста.
- Шаблон WebGL `Assets/WebGLTemplates/LanClient`.

## Протокол (минимальный)

- Сервер → клиенту при подключении: `W|<id>`.
- Клиент → сервер 15 раз/с: `P|<x>|<y>|<z>`.
- Сервер → всем клиентам 15 раз/с: `S|<id>,<x>,<y>,<z>|...`.
- `GET /status` — JSON с портом, числом клиентов и позициями игроков.

## Сборка

В Unity (проект `C:\Users\ICL\ZombieWavesLAN`) или батчем:

```
Unity.exe -batchMode -quit -projectPath "C:\Users\ICL\ZombieWavesLAN" ^
  -executeMethod LanPrototype.LanBuild.BuildWebGL -logFile "C:\Users\ICL\ZombieWavesLAN\Logs\lan_webgl_build.log"

Unity.exe -batchMode -quit -projectPath "C:\Users\ICL\ZombieWavesLAN" ^
  -executeMethod LanPrototype.LanBuild.BuildHostAndCopy -logFile "C:\Users\ICL\ZombieWavesLAN\Logs\lan_host_build.log"
```

Результат:
- `Builds\LanWebClient` — WebGL-клиент.
- `Builds\LanHost\LanHost.exe` + `Builds\LanHost\webclient` — Windows-хост.

### Важно про исходную игру в этой копии

Исходная игра автоматически создаёт свои HUD/меню при загрузке любой сцены
(`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]`).
Чтобы в LAN-сцене не появлялись чужие панели и мобильные контролы, эти атрибуты
в 17 файлах исходной игры обёрнуты в `#if !LAN_PROTOTYPE`. Символ `LAN_PROTOTYPE`
передаётся **только** в LAN-сборках через `BuildPlayerOptions.extraScriptingDefines`
(см. `LanBuild.cs`) — проект в редакторе и обычные сборки игры не меняются.
HUD прототипа использует шрифт `Resources/Fonts/Inter-Regular.ttf` (кириллица,
встроенный шрифт WebGL её не содержит).

## Как запустить

1. Запустить `Builds\LanHost\LanHost.exe` на ПК (при первом запуске разрешить доступ в брандмауэре для частных сетей).
2. В окне хоста будет адрес вида `http://192.168.x.x:8080`.
3. Открыть этот адрес в браузере на телефоне/ноутбуке в той же Wi-Fi сети.
4. Хост двигает зелёный куб (WASD/стрелки), клиент — свой куб (WASD/стрелки или зажатие экрана).
5. Проверка без браузера: `http://127.0.0.1:8080/status`.

Порт можно задать: `LanHost.exe -lanport 9000`.
