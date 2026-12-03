mergeInto(LibraryManager.library, {
  WJ_KeyboardAvailable: function () {
    return typeof wx !== 'undefined' && typeof wx.showKeyboard === 'function'
      && typeof wx.hideKeyboard === 'function' && typeof wx.onKeyboardInput === 'function'
      && typeof wx.onKeyboardConfirm === 'function' && typeof wx.onKeyboardComplete === 'function'
      && typeof wx.offKeyboardInput === 'function' && typeof wx.offKeyboardConfirm === 'function'
      && typeof wx.offKeyboardComplete === 'function' ? 1 : 0;
  },

  $WJKeyboard: {
    current: null,
    pending: null
  },

  $WJKeyboardFinish__deps: ['$WJKeyboard', '$WJWeChatBridgeNotify', '$WJKeyboardStart'],
  $WJKeyboardFinish: function (request) {
    if (WJKeyboard.current !== request) return;
    wx.offKeyboardInput(request.onInput);
    wx.offKeyboardConfirm(request.onConfirm);
    wx.offKeyboardComplete(request.onComplete);
    WJKeyboard.current = null;
    WJWeChatBridgeNotify(request.receiver, 'OnKeyboardClosed', request.session);
    WJKeyboardStart();
  },

  $WJKeyboardDismiss__deps: ['$WJKeyboardFinish'],
  $WJKeyboardDismiss: function (request) {
    if (request.hiding) return;
    request.hiding = true;
    try {
      wx.hideKeyboard({
        complete: function () {
          setTimeout(function () { WJKeyboardFinish(request); }, 0);
        }
      });
    } catch (error) {
      WJKeyboardFinish(request);
    }
  },

  $WJKeyboardStart__deps: ['$WJKeyboard', '$WJWeChatBridgeNotify', '$WJKeyboardFinish', '$WJKeyboardDismiss'],
  $WJKeyboardStart: function () {
    if (WJKeyboard.current || !WJKeyboard.pending) return;
    var request = WJKeyboard.pending;
    WJKeyboard.current = request;
    WJKeyboard.pending = null;
    request.onInput = function (event) {
      if (WJKeyboard.current === request && !request.hiding && event && typeof event.value === 'string') {
        WJWeChatBridgeNotify(request.receiver, 'OnKeyboardInput', request.session + ':' + event.value);
      }
    };
    request.onConfirm = function (event) {
      if (WJKeyboard.current !== request || request.hiding) return;
      request.onInput(event);
      WJKeyboardDismiss(request);
    };
    request.onComplete = function () { WJKeyboardFinish(request); };
    try {
      wx.onKeyboardInput(request.onInput);
      wx.onKeyboardConfirm(request.onConfirm);
      wx.onKeyboardComplete(request.onComplete);
      wx.showKeyboard({
        defaultValue: request.value,
        maxLength: request.limit,
        multiple: request.multiline,
        confirmHold: false,
        confirmType: 'done',
        fail: function () { WJKeyboardFinish(request); }
      });
    } catch (error) {
      WJKeyboardFinish(request);
    }
  },

  WJ_KeyboardShow__deps: ['$WJKeyboard', '$WJKeyboardStart', '$WJKeyboardDismiss'],
  WJ_KeyboardShow: function (receiver, session, value, limit, multiline) {
    WJKeyboard.pending = {
      receiver: UTF8ToString(receiver),
      session: session,
      value: UTF8ToString(value),
      limit: limit > 0 ? limit : 524288,
      multiline: !!multiline
    };
    if (WJKeyboard.current) WJKeyboardDismiss(WJKeyboard.current);
    else WJKeyboardStart();
  },

  WJ_KeyboardHide__deps: ['$WJKeyboard', '$WJKeyboardDismiss'],
  WJ_KeyboardHide: function (session) {
    if (WJKeyboard.pending && WJKeyboard.pending.session === session) WJKeyboard.pending = null;
    if (WJKeyboard.current && WJKeyboard.current.session === session) WJKeyboardDismiss(WJKeyboard.current);
  },

  WJ_GetHomeSafeArea: function (bounds) {
    if (typeof wx === 'undefined') return 0;
    try {
      var info = typeof wx.getWindowInfo === 'function' ? wx.getWindowInfo()
        : (typeof wx.getSystemInfoSync === 'function' ? wx.getSystemInfoSync() : null);
      if (!info) return 0;
      var width = info.windowWidth, height = info.windowHeight;
      if (!(width > 0 && height > 0 && isFinite(width) && isFinite(height))) return 0;
      var left = 0, top = 0, right = width, bottom = height;
      var safe = info.safeArea;
      if (safe && isFinite(safe.left) && isFinite(safe.top) && isFinite(safe.right) && isFinite(safe.bottom)
          && safe.right > safe.left && safe.bottom > safe.top) {
        left = Math.max(0, safe.left); top = Math.max(0, safe.top);
        right = Math.min(width, safe.right); bottom = Math.min(height, safe.bottom);
      }
      if (!(right > left && bottom > top)) return 0;
      var index = bounds >> 2;
      HEAPF32[index] = left / width;
      HEAPF32[index + 1] = (height - bottom) / height;
      HEAPF32[index + 2] = (right - left) / width;
      HEAPF32[index + 3] = (bottom - top) / height;
      return 1;
    } catch (ignored) { return 0; }
  },

  WJ_GetHomeCapsule: function (bounds) {
    if (typeof wx === 'undefined' || typeof wx.getMenuButtonBoundingClientRect !== 'function') return 0;
    try {
      var info = typeof wx.getWindowInfo === 'function' ? wx.getWindowInfo() : wx.getSystemInfoSync();
      var capsule = wx.getMenuButtonBoundingClientRect();
      var width = info.windowWidth, height = info.windowHeight;
      if (!(width > 0 && height > 0 && isFinite(width) && isFinite(height)) || !capsule
          || !(capsule.width > 0 && capsule.right > capsule.left && capsule.bottom > capsule.top)
          || capsule.left < 0 || capsule.right > width || capsule.top < 0 || capsule.bottom > height * 0.5) return 0;
      var index = bounds >> 2;
      HEAPF32[index] = Math.max(0, capsule.left - 8) / width;
      HEAPF32[index + 1] = Math.max(0, height - capsule.bottom - 8) / height;
      HEAPF32[index + 2] = (Math.min(width, capsule.right + 8) - Math.max(0, capsule.left - 8)) / width;
      HEAPF32[index + 3] = (Math.min(height, capsule.bottom + 8) - Math.max(0, capsule.top - 8)) / height;
      return 1;
    } catch (ignored) { return 0; }
  },

  $WJRealtimeState: {
    socket: null,
    receiverName: '',
    generation: 0
  },

  $WJFriendGiftState: {
    manager: null,
    openlink: '',
    generation: 0
  },

  $WJRealtimeNotify: function (method, value) {
    var receiverName = WJRealtimeState.receiverName;
    if (!receiverName) {
      return;
    }
    if (typeof SendMessage === 'function') {
      SendMessage(receiverName, method, value || '');
    } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
      GameGlobal.Module.SendMessage(receiverName, method, value || '');
    }
  },

  $WJWeChatBridgeNotify: function (receiverName, method, value) {
    if (!receiverName || !method) {
      return;
    }
    var payload = value === undefined || value === null ? '' : String(value);
    if (typeof SendMessage === 'function') {
      SendMessage(receiverName, method, payload);
    } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
      GameGlobal.Module.SendMessage(receiverName, method, payload);
    }
  },

  $WJWeChatBridgeErrorMessage: function (error, fallback) {
    if (error && error.errMsg) {
      return String(error.errMsg);
    }
    if (error && error.message) {
      return String(error.message);
    }
    if (typeof error === 'string' && error) {
      return error;
    }
    return fallback || '微信接口调用失败';
  },

  $WJWeChatBridgeParseObject: function (json) {
    if (typeof json !== 'string' || json.length > 262144) {
      return null;
    }
    try {
      var value = JSON.parse(json);
      return value && typeof value === 'object' && !Array.isArray(value) ? value : null;
    } catch (ignored) {
      return null;
    }
  },

  $WJWeChatBridgeNormalizeString: function (value, maximumLength) {
    if (typeof value !== 'string' || !value || value.length > maximumLength) {
      return null;
    }
    for (var index = 0; index < value.length; index++) {
      var code = value.charCodeAt(index);
      if (code < 32 || code === 127) {
        return null;
      }
    }
    return value;
  },

  $WJWeChatBridgeNormalizeStringList__deps: ['$WJWeChatBridgeNormalizeString'],
  $WJWeChatBridgeNormalizeStringList: function (value) {
    if (!Array.isArray(value) || value.length === 0 || value.length > 1000) {
      return null;
    }
    var normalized = [];
    for (var index = 0; index < value.length; index++) {
      var item = WJWeChatBridgeNormalizeString(value[index], 256);
      if (!item) {
        return null;
      }
      normalized.push(item);
    }
    return normalized;
  },

  $WJWeChatBridgeVersionAtLeast: function (current, minimum) {
    if (!minimum || !current) {
      return true;
    }
    var currentParts = String(current).split('.');
    var minimumParts = String(minimum).split('.');
    var length = Math.max(currentParts.length, minimumParts.length);
    for (var index = 0; index < length; index++) {
      var currentPart = parseInt(currentParts[index] || '0', 10) || 0;
      var minimumPart = parseInt(minimumParts[index] || '0', 10) || 0;
      if (currentPart > minimumPart) {
        return true;
      }
      if (currentPart < minimumPart) {
        return false;
      }
    }
    return true;
  },

  $WJWeChatBridgeSdkVersion: function () {
    if (typeof wx === 'undefined' || typeof wx.getSystemInfoSync !== 'function') {
      return '';
    }
    try {
      var systemInfo = wx.getSystemInfoSync();
      return systemInfo && systemInfo.SDKVersion ? String(systemInfo.SDKVersion) : '';
    } catch (ignored) {
      return '';
    }
  },

  WJ_WeChatLogin: function (receiverNamePtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var finished = false;
    var timeoutId = null;
    var send = function (method, value) {
      if (finished) return;
      finished = true;
      if (timeoutId !== null) clearTimeout(timeoutId);
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.login !== 'function') {
      send('OnWeChatLoginFailed', '当前环境不支持 wx.login');
      return;
    }

    // Some adapters fail to deliver a callback. Finish once and ignore a late
    // result, so a timeout cannot submit an old code during the next attempt.
    timeoutId = setTimeout(function () {
      send('OnWeChatLoginFailed', '微信登录超时，请检查网络后重试');
    }, 15000);
    try {
      wx.login({
        timeout: 15000,
        success: function (result) {
          if (result && result.code) {
            send('OnWeChatLoginCodeReceived', result.code);
          } else {
            send('OnWeChatLoginFailed', 'wx.login 未返回 code');
          }
        },
        fail: function (error) {
          send('OnWeChatLoginFailed', error && error.errMsg ? error.errMsg : 'wx.login 调用失败');
        }
      });
    } catch (error) {
      send('OnWeChatLoginFailed', error && error.message ? error.message : 'wx.login 调用失败');
    }
  },

  WJ_WeChatRequestPrivacyAuthorization: function (receiverNamePtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.requirePrivacyAuthorize !== 'function') {
      send('OnWeChatPrivacyAuthorizationFailed', '当前微信基础库不支持隐私授权接口');
      return;
    }

    wx.requirePrivacyAuthorize({
      success: function () {
        send('OnWeChatPrivacyAuthorized', '');
      },
      fail: function (error) {
        send(
          'OnWeChatPrivacyAuthorizationFailed',
          error && error.errMsg ? error.errMsg : '微信隐私授权未完成');
      }
    });
  },

  WJ_WeChatOpenPrivacyContract: function (receiverNamePtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.openPrivacyContract !== 'function') {
      send('OnWeChatPrivacyContractFailed', '当前微信基础库不支持打开隐私协议');
      return;
    }

    wx.openPrivacyContract({
      success: function () {
        send('OnWeChatPrivacyContractOpened', '');
      },
      fail: function (error) {
        send(
          'OnWeChatPrivacyContractFailed',
          error && error.errMsg ? error.errMsg : '打开微信隐私协议失败');
      }
    });
  },

  WJ_WeChatRequestPayment: function (receiverNamePtr, paymentParametersPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.requestPayment !== 'function') {
      send('OnWeChatPaymentFailed', '当前环境不支持 wx.requestPayment');
      return;
    }

    var parameters;
    try {
      parameters = JSON.parse(UTF8ToString(paymentParametersPtr));
    } catch (error) {
      send('OnWeChatPaymentFailed', '支付参数格式错误');
      return;
    }

    wx.requestPayment({
      timeStamp: parameters.timeStamp || '',
      nonceStr: parameters.nonceStr || '',
      'package': parameters.package || '',
      signType: parameters.signType || 'RSA',
      paySign: parameters.paySign || '',
      success: function () {
        send('OnWeChatPaymentSucceeded', 'success');
      },
      fail: function (error) {
        send('OnWeChatPaymentFailed', error && error.errMsg ? error.errMsg : '微信支付调用失败');
      }
    });
  },

  WJ_WeChatShowRewardedVideo: function (receiverNamePtr, watchIdPtr, adUnitIdPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var watchId = UTF8ToString(watchIdPtr);
    var adUnitId = UTF8ToString(adUnitIdPtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.createRewardedVideoAd !== 'function') {
      send('OnWeChatRewardedVideoFailed', '当前环境不支持 wx.createRewardedVideoAd');
      return;
    }
    if (!adUnitId) {
      send('OnWeChatRewardedVideoFailed', '服务器未返回广告位 ID');
      return;
    }

    var ad = wx.createRewardedVideoAd({ adUnitId: adUnitId });
    var settled = false;
    var cleanup = function () {
      if (ad.offClose) ad.offClose(onClose);
      if (ad.offError) ad.offError(onError);
    };
    var onClose = function (result) {
      if (settled) return;
      settled = true;
      cleanup();
      if (result && result.isEnded === true) {
        send('OnWeChatRewardedVideoCompleted', watchId);
      } else {
        send('OnWeChatRewardedVideoClosed', watchId);
      }
    };
    var onError = function (error) {
      if (settled) return;
      settled = true;
      cleanup();
      send('OnWeChatRewardedVideoFailed', error && error.errMsg ? error.errMsg : '激励视频加载失败');
    };

    ad.onClose(onClose);
    ad.onError(onError);
    ad.show().catch(function () {
      return ad.load().then(function () { return ad.show(); });
    }).catch(onError);
  },

  WJ_WeChatRequestSubscribeMessages: function (receiverNamePtr, requestJsonPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx === 'undefined' || typeof wx.requestSubscribeMessage !== 'function') {
      send('OnWeChatSubscribeFailed', '当前环境不支持 wx.requestSubscribeMessage');
      return;
    }

    var request;
    try {
      request = JSON.parse(UTF8ToString(requestJsonPtr));
    } catch (error) {
      send('OnWeChatSubscribeFailed', '订阅模板参数格式错误');
      return;
    }
    var templateIds = request && request.templateIds ? request.templateIds : [];
    if (!templateIds.length) {
      send('OnWeChatSubscribeFailed', '没有可申请的订阅模板');
      return;
    }

    wx.requestSubscribeMessage({
      tmplIds: templateIds,
      success: function (result) {
        var items = [];
        for (var i = 0; i < templateIds.length; i++) {
          var templateId = templateIds[i];
          items.push({
            templateId: templateId,
            status: result && result[templateId] ? result[templateId] : 'reject'
          });
        }
        send('OnWeChatSubscribeResult', JSON.stringify({ results: items }));
      },
      fail: function (error) {
        send('OnWeChatSubscribeFailed', error && error.errMsg ? error.errMsg : '微信订阅授权失败');
      }
    });
  },

  WJ_WeChatSupportsAvatarSelection: function () {
    return typeof wx !== 'undefined' && typeof wx.chooseMedia === 'function'
      && typeof wx.getFileSystemManager === 'function' ? 1 : 0;
  },

  WJ_WeChatChooseAvatar: function (receiverNamePtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };

    if (typeof wx !== 'undefined' && typeof wx.chooseMedia === 'function' && typeof wx.getFileSystemManager === 'function') {
      wx.chooseMedia({
        count: 1,
        mediaType: ['image'],
        sourceType: ['album', 'camera'],
        sizeType: ['compressed'],
        success: function (result) {
          var file = result && result.tempFiles && result.tempFiles.length ? result.tempFiles[0] : null;
          var filePath = file && file.tempFilePath ? file.tempFilePath : '';
          if (!filePath) {
            send('OnAvatarSelectionFailed', '微信未返回头像临时文件');
            return;
          }

          wx.getFileSystemManager().readFile({
            filePath: filePath,
            encoding: 'base64',
            success: function (readResult) {
              var lowerPath = filePath.toLowerCase();
              var isPng = lowerPath.lastIndexOf('.png') === lowerPath.length - 4;
              send('OnAvatarSelected', JSON.stringify({
                fileName: isPng ? 'avatar.png' : 'avatar.jpg',
                mimeType: isPng ? 'image/png' : 'image/jpeg',
                base64Data: readResult && readResult.data ? readResult.data : ''
              }));
            },
            fail: function (error) {
              send('OnAvatarSelectionFailed', error && error.errMsg ? error.errMsg : '读取头像文件失败');
            }
          });
        },
        fail: function (error) {
          send('OnAvatarSelectionFailed', error && error.errMsg ? error.errMsg : '头像选择已取消');
        }
      });
      return;
    }

    send('OnAvatarSelectionFailed', '当前平台不支持微信主动图片选择');
  },


  WJ_WeChatSyncFriendLevel: function (level) {
    if (typeof wx === 'undefined' || typeof wx.setUserCloudStorage !== 'function') {
      return;
    }

    wx.setUserCloudStorage({
      KVDataList: [
        { key: 'player_level', value: String(Math.max(0, level || 0)) }
      ],
      fail: function (error) {
        if (typeof console !== 'undefined' && console.warn) {
          console.warn('同步微信好友等级失败', error);
        }
      }
    });
  },

  WJ_WeChatGetFriendCloudStorage__deps: [
    '$WJWeChatBridgeNotify',
    '$WJWeChatBridgeErrorMessage',
    '$WJWeChatBridgeParseObject',
    '$WJWeChatBridgeNormalizeStringList',
    '$WJWeChatBridgeVersionAtLeast',
    '$WJWeChatBridgeSdkVersion'
  ],
  WJ_WeChatGetFriendCloudStorage: function (receiverNamePtr, requestJsonPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var settled = false;
    var finish = function (method, value) {
      if (settled) {
        return;
      }
      settled = true;
      WJWeChatBridgeNotify(receiverName, method, value);
    };
    var fail = function (error) {
      finish(
        'OnWeChatFriendCloudStorageFailed',
        WJWeChatBridgeErrorMessage(error, '读取微信好友云存储失败'));
    };

    if (typeof wx === 'undefined' || typeof wx.getFriendCloudStorage !== 'function') {
      fail('当前环境不支持 wx.getFriendCloudStorage');
      return;
    }

    var request = WJWeChatBridgeParseObject(UTF8ToString(requestJsonPtr));
    if (!request) {
      fail('微信好友云存储参数格式错误');
      return;
    }

    var keyList = WJWeChatBridgeNormalizeStringList(request.keyList);
    if (!keyList) {
      fail('微信好友云存储 keyList 不能为空或包含非法值');
      return;
    }
    if (!WJWeChatBridgeVersionAtLeast(WJWeChatBridgeSdkVersion(), '3.11.2')) {
      fail('微信基础库版本过低，需要 3.11.2 或更高版本');
      return;
    }

    try {
      wx.getFriendCloudStorage({
        keyList: keyList,
        success: function (result) {
          var payload;
          try {
            payload = JSON.stringify(result || { data: [] });
          } catch (error) {
            fail('微信好友云存储返回结果格式错误');
            return;
          }
          finish('OnWeChatFriendCloudStorageSucceeded', payload || '{"data":[]}');
        },
        fail: fail
      });
    } catch (error) {
      fail(error);
    }
  },

  WJ_WeChatGetFriendSendGiftStatus__deps: [
    '$WJWeChatBridgeNotify',
    '$WJWeChatBridgeErrorMessage',
    '$WJWeChatBridgeParseObject',
    '$WJWeChatBridgeNormalizeString',
    '$WJWeChatBridgeNormalizeStringList',
    '$WJWeChatBridgeVersionAtLeast',
    '$WJWeChatBridgeSdkVersion'
  ],
  WJ_WeChatGetFriendSendGiftStatus: function (receiverNamePtr, requestJsonPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var settled = false;
    var finish = function (method, value) {
      if (settled) {
        return;
      }
      settled = true;
      WJWeChatBridgeNotify(receiverName, method, value);
    };
    var fail = function (error) {
      finish(
        'OnWeChatFriendSendGiftStatusFailed',
        WJWeChatBridgeErrorMessage(error, '查询微信好友送礼状态失败'));
    };

    if (typeof wx === 'undefined' || typeof wx.getFriendSendGiftStatus !== 'function') {
      fail('当前环境不支持 wx.getFriendSendGiftStatus');
      return;
    }

    var request = WJWeChatBridgeParseObject(UTF8ToString(requestJsonPtr));
    if (!request) {
      fail('微信好友送礼状态参数格式错误');
      return;
    }

    var giftId = WJWeChatBridgeNormalizeString(request.giftId, 256);
    var openidList = WJWeChatBridgeNormalizeStringList(request.openidList);
    if (!giftId || !openidList) {
      fail('微信好友送礼状态 giftId 或 openidList 无效');
      return;
    }
    if (!WJWeChatBridgeVersionAtLeast(WJWeChatBridgeSdkVersion(), '3.11.2')) {
      fail('微信基础库版本过低，需要 3.11.2 或更高版本');
      return;
    }

    try {
      wx.getFriendSendGiftStatus({
        giftId: giftId,
        openidList: openidList,
        success: function (result) {
          var payload;
          try {
            payload = JSON.stringify(result || { data: [] });
          } catch (error) {
            fail('微信好友送礼状态返回结果格式错误');
            return;
          }
          finish('OnWeChatFriendSendGiftStatusSucceeded', payload || '{"data":[]}');
        },
        fail: fail
      });
    } catch (error) {
      fail(error);
    }
  },

  WJ_WeChatSendGiftToFriend__deps: [
    '$WJWeChatBridgeNotify',
    '$WJWeChatBridgeErrorMessage',
    '$WJWeChatBridgeParseObject',
    '$WJWeChatBridgeNormalizeString',
    '$WJWeChatBridgeVersionAtLeast',
    '$WJWeChatBridgeSdkVersion'
  ],
  WJ_WeChatSendGiftToFriend: function (receiverNamePtr, requestJsonPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var settled = false;
    var finish = function (method, value) {
      if (settled) {
        return;
      }
      settled = true;
      WJWeChatBridgeNotify(receiverName, method, value);
    };
    var fail = function (error) {
      finish(
        'OnWeChatSendGiftToFriendFailed',
        WJWeChatBridgeErrorMessage(error, '微信好友赠礼失败'));
    };

    if (typeof wx === 'undefined' || typeof wx.sendGiftToFriend !== 'function') {
      fail('当前环境不支持 wx.sendGiftToFriend');
      return;
    }

    var request = WJWeChatBridgeParseObject(UTF8ToString(requestJsonPtr));
    if (!request) {
      fail('微信好友赠礼参数格式错误');
      return;
    }

    var giftId = WJWeChatBridgeNormalizeString(request.giftId, 256);
    var openid = WJWeChatBridgeNormalizeString(request.openid, 256);
    if (!giftId || !openid) {
      fail('微信好友赠礼 giftId 或 openid 无效');
      return;
    }
    if (!WJWeChatBridgeVersionAtLeast(WJWeChatBridgeSdkVersion(), '3.11.2')) {
      fail('微信基础库版本过低，需要 3.11.2 或更高版本');
      return;
    }

    try {
      wx.sendGiftToFriend({
        giftId: giftId,
        openid: openid,
        success: function (result) {
          var payload = 'success';
          if (result !== undefined && result !== null) {
            try {
              payload = JSON.stringify(result) || 'success';
            } catch (error) {
              payload = 'success';
            }
          }
          finish('OnWeChatSendGiftToFriendSucceeded', payload);
        },
        fail: fail
      });
    } catch (error) {
      fail(error);
    }
  },

  WJ_WeChatPostMessageToOpenDataContext__deps: [
    '$WJWeChatBridgeNotify',
    '$WJWeChatBridgeErrorMessage',
    '$WJWeChatBridgeParseObject'
  ],
  WJ_WeChatPostMessageToOpenDataContext: function (receiverNamePtr, messageJsonPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var settled = false;
    var finish = function (method, value) {
      if (settled) {
        return;
      }
      settled = true;
      WJWeChatBridgeNotify(receiverName, method, value);
    };
    var fail = function (error) {
      finish(
        'OnWeChatOpenDataMessageFailed',
        WJWeChatBridgeErrorMessage(error, '发送开放数据域消息失败'));
    };

    if (typeof wx === 'undefined' || typeof wx.getOpenDataContext !== 'function') {
      fail('当前环境不支持 wx.getOpenDataContext');
      return;
    }

    var message = WJWeChatBridgeParseObject(UTF8ToString(messageJsonPtr));
    if (!message) {
      fail('开放数据域消息必须是合法 JSON 对象');
      return;
    }

    var openDataContext;
    try {
      openDataContext = wx.getOpenDataContext();
    } catch (error) {
      fail(error);
      return;
    }
    if (!openDataContext || typeof openDataContext.postMessage !== 'function') {
      fail('当前环境不支持开放数据域 postMessage');
      return;
    }

    try {
      var postResult = openDataContext.postMessage(message);
      if (postResult && typeof postResult.then === 'function') {
        postResult.then(
          function () { finish('OnWeChatOpenDataMessageSucceeded', 'posted'); },
          fail);
      } else {
        finish('OnWeChatOpenDataMessageSucceeded', 'posted');
      }
    } catch (error) {
      fail(error);
    }
  },

  WJ_WeChatOpenFriendGiftPage__deps: ['$WJFriendGiftState'],
  WJ_WeChatOpenFriendGiftPage: function (receiverNamePtr, openlinkPtr, minimumVersionPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var openlink = UTF8ToString(openlinkPtr);
    var minimumVersion = UTF8ToString(minimumVersionPtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };
    var versionAtLeast = function (current, minimum) {
      if (!minimum) return true;
      var currentParts = String(current || '').split('.');
      var minimumParts = String(minimum || '').split('.');
      var length = Math.max(currentParts.length, minimumParts.length);
      for (var i = 0; i < length; i++) {
        var currentPart = parseInt(currentParts[i] || '0', 10) || 0;
        var minimumPart = parseInt(minimumParts[i] || '0', 10) || 0;
        if (currentPart > minimumPart) return true;
        if (currentPart < minimumPart) return false;
      }
      return true;
    };

    if (typeof wx === 'undefined' || typeof wx.createPageManager !== 'function') {
      send('OnWeChatFriendGiftPageFailed', '当前微信基础库不支持好友赠礼页面');
      return;
    }
    if (!openlink) {
      send('OnWeChatFriendGiftPageFailed', '服务器未返回好友赠礼 OPENLINK');
      return;
    }

    var sdkVersion = '';
    try {
      sdkVersion = wx.getSystemInfoSync && wx.getSystemInfoSync().SDKVersion
        ? wx.getSystemInfoSync().SDKVersion
        : '';
    } catch (ignored) {}
    if (!versionAtLeast(sdkVersion, minimumVersion)) {
      send('OnWeChatFriendGiftPageFailed', '微信基础库版本过低，需要 ' + minimumVersion + ' 或更高版本');
      return;
    }

    if (WJFriendGiftState.manager && WJFriendGiftState.openlink !== openlink) {
      try { WJFriendGiftState.manager.destroy(); } catch (ignored) {}
      WJFriendGiftState.manager = null;
    }
    if (!WJFriendGiftState.manager) {
      WJFriendGiftState.manager = wx.createPageManager();
      WJFriendGiftState.openlink = openlink;
    }

    var generation = ++WJFriendGiftState.generation;
    var manager = WJFriendGiftState.manager;
    var options = { openlink: openlink };
    Promise.resolve(manager.load(options))
      .then(function () { return manager.show(options); })
      .then(function () {
        if (generation === WJFriendGiftState.generation) {
          send('OnWeChatFriendGiftPageOpened', 'opened');
        }
      })
      .catch(function (error) {
        if (generation === WJFriendGiftState.generation) {
          send(
            'OnWeChatFriendGiftPageFailed',
            error && error.errMsg ? error.errMsg : '微信好友赠礼页面打开失败');
        }
      });
  },

  WJ_WeChatDestroyFriendGiftPage__deps: ['$WJFriendGiftState'],
  WJ_WeChatDestroyFriendGiftPage: function () {
    WJFriendGiftState.generation++;
    if (WJFriendGiftState.manager) {
      try { WJFriendGiftState.manager.destroy(); } catch (ignored) {}
    }
    WJFriendGiftState.manager = null;
    WJFriendGiftState.openlink = '';
  },

  WJ_WeChatOpenCustomerServiceConversation: function (
    receiverNamePtr,
    sessionFromPtr,
    showMessageCard,
    sendMessageTitlePtr,
    sendMessagePathPtr,
    sendMessageImgPtr,
    minimumVersionPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var sessionFrom = UTF8ToString(sessionFromPtr);
    var sendMessageTitle = UTF8ToString(sendMessageTitlePtr);
    var sendMessagePath = UTF8ToString(sendMessagePathPtr);
    var sendMessageImg = UTF8ToString(sendMessageImgPtr);
    var minimumVersion = UTF8ToString(minimumVersionPtr);
    var send = function (method, value) {
      if (typeof SendMessage === 'function') {
        SendMessage(receiverName, method, value || '');
      } else if (typeof GameGlobal !== 'undefined' && GameGlobal.Module && GameGlobal.Module.SendMessage) {
        GameGlobal.Module.SendMessage(receiverName, method, value || '');
      }
    };
    var versionAtLeast = function (current, minimum) {
      if (!minimum) return true;
      var currentParts = String(current || '').split('.');
      var minimumParts = String(minimum || '').split('.');
      var length = Math.max(currentParts.length, minimumParts.length);
      for (var i = 0; i < length; i++) {
        var currentPart = parseInt(currentParts[i] || '0', 10) || 0;
        var minimumPart = parseInt(minimumParts[i] || '0', 10) || 0;
        if (currentPart > minimumPart) return true;
        if (currentPart < minimumPart) return false;
      }
      return true;
    };

    if (typeof wx === 'undefined' || typeof wx.openCustomerServiceConversation !== 'function') {
      send('OnWeChatCustomerServiceFailed', '当前微信基础库不支持客服会话');
      return;
    }

    var sdkVersion = '';
    try {
      sdkVersion = wx.getSystemInfoSync && wx.getSystemInfoSync().SDKVersion
        ? wx.getSystemInfoSync().SDKVersion
        : '';
    } catch (ignored) {}
    if (!versionAtLeast(sdkVersion, minimumVersion)) {
      send('OnWeChatCustomerServiceFailed', '微信基础库版本过低，需要 ' + minimumVersion + ' 或更高版本');
      return;
    }

    var options = {
      sessionFrom: sessionFrom,
      showMessageCard: !!showMessageCard,
      success: function () { send('OnWeChatCustomerServiceOpened', 'opened'); },
      fail: function (error) {
        send('OnWeChatCustomerServiceFailed', error && error.errMsg ? error.errMsg : '客服会话打开失败');
      }
    };
    if (showMessageCard) {
      if (sendMessageTitle) options.sendMessageTitle = sendMessageTitle;
      if (sendMessagePath) options.sendMessagePath = sendMessagePath;
      if (sendMessageImg) options.sendMessageImg = sendMessageImg;
    }

    try {
      wx.openCustomerServiceConversation(options);
    } catch (error) {
      send('OnWeChatCustomerServiceFailed', error && error.message ? error.message : '客服会话调用失败');
    }
  },

  WJ_RealtimeConnect__deps: ['$WJRealtimeState', '$WJRealtimeNotify'],
  WJ_RealtimeConnect: function (receiverNamePtr, urlPtr, authorizationPtr, channelPtr, versionPtr) {
    var receiverName = UTF8ToString(receiverNamePtr);
    var url = UTF8ToString(urlPtr);
    var authorization = UTF8ToString(authorizationPtr);
    var channel = UTF8ToString(channelPtr);
    var version = UTF8ToString(versionPtr);
    WJRealtimeState.receiverName = receiverName;
    var generation = ++WJRealtimeState.generation;
    var notifyCurrent = function (method, value) {
      if (WJRealtimeState.generation === generation) {
        WJRealtimeNotify(method, value);
      }
    };

    if (WJRealtimeState.socket) {
      var previousSocket = WJRealtimeState.socket;
      WJRealtimeState.socket = null;
      try {
        previousSocket.close({ reason: 'reconnect', fail: function () {} });
      } catch (ignored) {}
    }

    if (typeof wx !== 'undefined' && typeof wx.connectSocket === 'function') {
      var task;
      try {
        task = wx.connectSocket({
          url: url,
          header: { Authorization: authorization, 'X-Client-Channel': channel, 'X-Client-Version-Code': version },
          fail: function (error) { notifyCurrent('OnRealtimeError', error && error.errMsg ? error.errMsg : 'WebSocket error'); }
        });
      } catch (error) {
        notifyCurrent('OnRealtimeError', error && error.message ? error.message : 'WebSocket error');
        return;
      }
      if (!task || typeof task.onOpen !== 'function') {
        notifyCurrent('OnRealtimeError', 'WebSocket task unavailable');
        return;
      }
      WJRealtimeState.socket = task;
      task.onOpen(function () { notifyCurrent('OnRealtimeOpened', 'connected'); });
      task.onMessage(function (event) { notifyCurrent('OnRealtimeMessage', event && event.data ? event.data : ''); });
      task.onClose(function (event) {
        if (WJRealtimeState.generation === generation && WJRealtimeState.socket === task) WJRealtimeState.socket = null;
        notifyCurrent('OnRealtimeClosed', event && event.reason ? event.reason : 'closed');
      });
      task.onError(function (error) { notifyCurrent('OnRealtimeError', error && error.errMsg ? error.errMsg : 'WebSocket error'); });
      return;
    }

    notifyCurrent(
      'OnRealtimeError',
      'Browser WebSocket cannot send the required Authorization handshake header.'
    );
  },

  WJ_RealtimeSend__deps: ['$WJRealtimeState'],
  WJ_RealtimeSend: function (messagePtr) {
    var socket = WJRealtimeState.socket;
    if (!socket) {
      return;
    }

    var message = UTF8ToString(messagePtr);
    if (typeof socket.send === 'function') {
      if (typeof wx !== 'undefined' && socket.onOpen && socket.onMessage) {
        socket.send({ data: message });
      } else if (socket.readyState === 1) {
        socket.send(message);
      }
    }
  },

  WJ_RealtimeClose__deps: ['$WJRealtimeState'],
  WJ_RealtimeClose: function () {
    if (!WJRealtimeState.socket) {
      return;
    }
    WJRealtimeState.generation++;
    var socket = WJRealtimeState.socket;
    WJRealtimeState.socket = null;
    try {
      if (typeof wx !== 'undefined' && typeof socket.onOpen === 'function') {
        socket.close({ reason: 'client close', fail: function () {} });
      } else {
        socket.close(1000, 'client close');
      }
    } catch (error) {
      try { socket.close(); } catch (ignored) {}
    }
  }
});
