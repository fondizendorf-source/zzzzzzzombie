/*
 * Yandex Games SDK bridge for Unity WebGL.
 *
 * The SDK is loaded dynamically from /sdk.js only: Yandex hosting serves it at
 * the site root, and absolute CDN URLs are not allowed in the build.
 * All async results are delivered to C# as JSON envelopes through
 * SendMessage(<callbackObject>, "OnYandexMessage", json).
 */
var YandexGamesBridge = {
    $YG: {
        callbackObject: "",
        ysdk: null,
        player: null,
        initialized: false,
        initializing: false,
        sdkPromise: null,
        adBusy: null,
        visibilityHooked: false
    },

    YandexGames_Init: function (callbackObject, configJson) {
        var state = YG;
        state.callbackObject = UTF8ToString(callbackObject);

        function sendEvent(name, data) {
            try {
                SendMessage(state.callbackObject, "OnYandexMessage", JSON.stringify({
                    type: "event",
                    name: name,
                    data: data || {}
                }));
            } catch (e) {
                console.warn("[YandexGames] SendMessage failed", e);
            }
        }

        function loadScript(url) {
            return new Promise(function (resolve, reject) {
                var script = document.createElement("script");
                script.src = url;
                script.async = true;
                var finished = false;
                var timer = setTimeout(function () {
                    if (finished) return;
                    finished = true;
                    reject(new Error("timeout: " + url));
                }, 10000);
                script.onload = function () {
                    if (finished) return;
                    finished = true;
                    clearTimeout(timer);
                    resolve();
                };
                script.onerror = function () {
                    if (finished) return;
                    finished = true;
                    clearTimeout(timer);
                    reject(new Error("failed: " + url));
                };
                document.head.appendChild(script);
            });
        }

        function loadSdk() {
            if (window.YaGames) return Promise.resolve();
            if (state.sdkPromise) return state.sdkPromise;
            // Only relative paths: Yandex hosting serves the SDK from /sdk.js.
            var urls = ["/sdk.js", "sdk.js"];
            function tryNext(index) {
                if (index >= urls.length) return Promise.reject(new Error("Yandex SDK is unavailable"));
                return loadScript(urls[index]).then(function () {
                    if (!window.YaGames) throw new Error("YaGames is not defined after " + urls[index]);
                }).catch(function () {
                    return tryNext(index + 1);
                });
            }
            state.sdkPromise = tryNext(0);
            return state.sdkPromise;
        }

        function playerInfo() {
            var p = state.player;
            if (!p) return { authorized: false, id: "", name: "", photo: "", signature: "" };
            var id = "";
            var name = "";
            var photo = "";
            var authorized = false;
            var signature = "";
            try { id = p.getUniqueID ? p.getUniqueID() : ""; } catch (e) { }
            try { name = p.getName ? p.getName() : ""; } catch (e) { }
            try { photo = p.getPhoto ? p.getPhoto("small") : ""; } catch (e) { }
            try { authorized = p.isAuthorized ? p.isAuthorized() : false; } catch (e) { }
            try { signature = p.signature || ""; } catch (e) { }
            return {
                authorized: !!authorized,
                id: id || "",
                name: name || "",
                photo: photo || "",
                signature: signature || ""
            };
        }

        function attachPlatformEvents(ysdk) {
            try {
                ysdk.on("game_api_pause", function () { sendEvent("pause", { source: "sdk" }); });
                ysdk.on("game_api_resume", function () { sendEvent("resume", { source: "sdk" }); });
            } catch (e) {
                console.warn("[YandexGames] Could not subscribe to pause events", e);
            }

            if (!state.visibilityHooked && typeof document !== "undefined") {
                state.visibilityHooked = true;
                document.addEventListener("visibilitychange", function () {
                    sendEvent("visibility", { hidden: !!document.hidden });
                });
            }
        }

        function init() {
            if (state.initialized) {
                sendEvent("init", {
                    available: true,
                    player: playerInfo(),
                    language: language(),
                    environment: {},
                    serverTime: serverTime()
                });
                return;
            }
            if (state.initializing) return;
            state.initializing = true;

            loadSdk().then(function () {
                // signed: true makes payments return signatures for server checks.
                return window.YaGames.init({ signed: true });
            }).then(function (ysdk) {
                state.ysdk = ysdk;
                attachPlatformEvents(ysdk);

                var playerPromise;
                try {
                    playerPromise = ysdk.getPlayer({ signed: true }).catch(function () {
                        return ysdk.getPlayer().catch(function () { return null; });
                    });
                } catch (e) {
                    playerPromise = Promise.resolve(null);
                }

                return playerPromise.then(function (player) {
                    state.player = player || null;
                    state.initialized = true;
                    state.initializing = false;

                    var env = ysdk.environment || {};
                    var i18n = env.i18n || {};
                    var app = env.app || {};
                    var browser = env.browser || {};
                    var deviceInfo = ysdk.deviceInfo || {};

                    sendEvent("init", {
                        available: true,
                        player: playerInfo(),
                        language: i18n.lang || browser.lang || "ru",
                        environment: {
                            appId: app.id || "",
                            deviceType: deviceInfo.type || "",
                            browserLang: browser.lang || "",
                            tld: i18n.tld || ""
                        },
                        serverTime: serverTime()
                    });
                });
            }).catch(function (error) {
                state.initializing = false;
                var message = error && error.message ? error.message : String(error);
                sendEvent("init_error", { message: message });
            });
        }

        init();
    },

    YandexGames_LoadingReady: function () {
        try {
            if (YG.ysdk && YG.ysdk.features && YG.ysdk.features.LoadingAPI) {
                YG.ysdk.features.LoadingAPI.ready();
            }
        } catch (e) {
            console.warn("[YandexGames] LoadingAPI.ready failed", e);
        }
    },

    YandexGames_GameplayStart: function () {
        try {
            if (YG.ysdk && YG.ysdk.features && YG.ysdk.features.GameplayAPI) {
                YG.ysdk.features.GameplayAPI.start();
            }
        } catch (e) {
            console.warn("[YandexGames] GameplayAPI.start failed", e);
        }
    },

    YandexGames_GameplayStop: function () {
        try {
            if (YG.ysdk && YG.ysdk.features && YG.ysdk.features.GameplayAPI) {
                YG.ysdk.features.GameplayAPI.stop();
            }
        } catch (e) {
            console.warn("[YandexGames] GameplayAPI.stop failed", e);
        }
    },

    YandexGames_ShowFullscreen: function (requestId) {
        var id = UTF8ToString(requestId);
        showAd("fullscreen", id);
    },

    YandexGames_ShowRewarded: function (requestId) {
        var id = UTF8ToString(requestId);
        showAd("rewarded", id);
    },

    YandexGames_SetBanner: function (requestId, show) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.adv) {
            respond(id, false, null, "SDK is not initialized");
            return;
        }
        var action = show ? state.ysdk.adv.showBannerAdv() : state.ysdk.adv.hideBannerAdv();
        if (!action || !action.then) {
            respond(id, true, { stickyAdvIsShowing: !!show });
            return;
        }
        action.then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_GetBannerStatus: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.adv) {
            respond(id, false, null, "SDK is not initialized");
            return;
        }
        state.ysdk.adv.getBannerAdvStatus().then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_PlayerGetData: function (requestId, keysJson) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.player) {
            respond(id, false, null, "Player is not available");
            return;
        }
        var keys = null;
        try {
            var parsed = JSON.parse(UTF8ToString(keysJson));
            if (Array.isArray(parsed)) keys = parsed;
        } catch (e) { }
        var action = keys ? state.player.getData(keys) : state.player.getData();
        action.then(function (data) {
            respond(id, true, data || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_PlayerSetData: function (requestId, dataJson) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.player) {
            respond(id, false, null, "Player is not available");
            return;
        }
        var data;
        try { data = JSON.parse(UTF8ToString(dataJson)); }
        catch (e) {
            respond(id, false, null, "Invalid JSON");
            return;
        }
        state.player.setData(data, true).then(function () {
            respond(id, true, { saved: true });
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_OpenAuthDialog: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.auth) {
            respond(id, false, null, "Auth is not available");
            return;
        }
        state.ysdk.auth.openAuthDialog().then(function () {
            return state.ysdk.getPlayer({ signed: true });
        }).then(function (player) {
            state.player = player;
            respond(id, true, { authorized: true });
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_LeaderboardSetScore: function (requestId, board, score, extraData) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.leaderboards) {
            respond(id, false, null, "Leaderboards are not available");
            return;
        }
        var boardName = UTF8ToString(board);
        var extra = UTF8ToString(extraData);
        state.ysdk.leaderboards.setScore(boardName, score, extra).then(function () {
            respond(id, true, { saved: true });
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_LeaderboardGetEntries: function (requestId, board, top, around) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.leaderboards) {
            respond(id, false, null, "Leaderboards are not available");
            return;
        }
        state.ysdk.leaderboards.getEntries(UTF8ToString(board), {
            quantityTop: top || 10,
            includeUser: true,
            quantityAround: around || 3
        }).then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_Purchase: function (requestId, productId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.payments) {
            respond(id, false, null, "Payments are not available");
            return;
        }
        state.ysdk.payments.purchase({ id: UTF8ToString(productId) }).then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_GetPurchases: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.payments) {
            respond(id, false, null, "Payments are not available");
            return;
        }
        state.ysdk.payments.getPurchases().then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_ConsumePurchase: function (requestId, purchaseToken) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.payments) {
            respond(id, false, null, "Payments are not available");
            return;
        }
        state.ysdk.payments.consumePurchase(UTF8ToString(purchaseToken)).then(function () {
            respond(id, true, { consumed: true });
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_CanReview: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.feedback) {
            respond(id, false, null, "Feedback is not available");
            return;
        }
        state.ysdk.feedback.canReview().then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_RequestReview: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.feedback) {
            respond(id, false, null, "Feedback is not available");
            return;
        }
        state.ysdk.feedback.requestReview().then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_GetFlags: function (requestId) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.getFlags) {
            respond(id, false, null, "Flags are not available");
            return;
        }
        Promise.resolve(state.ysdk.getFlags()).then(function (result) {
            respond(id, true, result || {});
        }).catch(function (error) {
            respond(id, false, null, errorText(error));
        });
    },

    YandexGames_IsAvailable: function (requestId, methodName) {
        var id = UTF8ToString(requestId);
        var state = YG;
        if (!state.ysdk || !state.ysdk.isAvailableMethod) {
            respond(id, true, { available: false });
            return;
        }
        Promise.resolve(state.ysdk.isAvailableMethod(UTF8ToString(methodName))).then(function (available) {
            respond(id, true, { available: !!available });
        }).catch(function () {
            respond(id, true, { available: false });
        });
    },

    YandexGames_ServerTime: function () {
        try {
            if (YG.ysdk && YG.ysdk.serverTime) return String(YG.ysdk.serverTime());
        } catch (e) { }
        return String(Date.now());
    },

    YandexGames_GetLanguage: function () {
        return stringToNewUTF8(language());
    },

    // ---------------------------------------------------------------------
    // Internal helpers (prefixed with $ so they are not exported to C#)
    // ---------------------------------------------------------------------

    $language: function () {
        try {
            var env = YG.ysdk.environment || {};
            var i18n = env.i18n || {};
            var browser = env.browser || {};
            return i18n.lang || browser.lang || navigator.language || "ru";
        } catch (e) {
            return "ru";
        }
    },

    $serverTime: function () {
        try {
            if (YG.ysdk && YG.ysdk.serverTime) return YG.ysdk.serverTime();
        } catch (e) { }
        return Date.now();
    },

    $errorText: function (error) {
        if (!error) return "Unknown error";
        if (typeof error === "string") return error;
        if (error.message) return error.message;
        try { return JSON.stringify(error); } catch (e) { return String(error); }
    },

    $respond: function (requestId, ok, data, error) {
        try {
            SendMessage(YG.callbackObject, "OnYandexMessage", JSON.stringify({
                type: "response",
                id: requestId,
                ok: !!ok,
                data: data === undefined ? null : data,
                error: error || ""
            }));
        } catch (e) {
            console.warn("[YandexGames] response SendMessage failed", e);
        }
    },

    $showAd: function (format, requestId) {
        var state = YG;
        if (!state.ysdk || !state.ysdk.adv) {
            respond(requestId, false, null, "SDK is not initialized");
            return;
        }
        if (state.adBusy) {
            respond(requestId, false, null, "AD_IN_PROGRESS");
            return;
        }

        var ad = { format: format, requestId: requestId, rewarded: false, done: false };
        state.adBusy = ad;

        function sendEvent(name, data) {
            try {
                SendMessage(state.callbackObject, "OnYandexMessage", JSON.stringify({
                    type: "event", name: name, data: data || {}
                }));
            } catch (e) { }
        }

        function finish(wasShown, error) {
            if (ad.done) return;
            ad.done = true;
            if (state.adBusy === ad) state.adBusy = null;
            if (error) {
                respond(requestId, false, null, errorText(error));
            } else {
                respond(requestId, true, {
                    wasShown: !!wasShown,
                    rewarded: !!ad.rewarded,
                    format: format
                });
            }
            sendEvent("ad_closed", { format: format, wasShown: !!wasShown, rewarded: !!ad.rewarded });
        }

        sendEvent("ad_opened", { format: format });

        var callbacks = {
            onOpen: function () { sendEvent("ad_opened", { format: format, confirmed: true }); },
            onClose: function (wasShown) { finish(wasShown, null); },
            onError: function (error) {
                sendEvent("ad_error", { format: format, message: errorText(error) });
                finish(false, error);
            }
        };

        try {
            if (format === "rewarded") {
                callbacks.onRewarded = function () {
                    ad.rewarded = true;
                    sendEvent("ad_rewarded", { format: format });
                };
                state.ysdk.adv.showRewardedVideo({ callbacks: callbacks });
            } else {
                state.ysdk.adv.showFullscreenAdv({ callbacks: callbacks });
            }
        } catch (error) {
            finish(false, error);
        }
    }
};

// Emscripten's jsifier only includes $ symbols that are declared as
// dependencies. Without this every helper below would be dropped from the
// generated framework even though the exported functions reference it.
autoAddDeps(YandexGamesBridge, '$YG');
autoAddDeps(YandexGamesBridge, '$language');
autoAddDeps(YandexGamesBridge, '$serverTime');
autoAddDeps(YandexGamesBridge, '$errorText');
autoAddDeps(YandexGamesBridge, '$respond');
autoAddDeps(YandexGamesBridge, '$showAd');

mergeInto(LibraryManager.library, YandexGamesBridge);
