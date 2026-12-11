/*  Synx Telemetry — Instrument Cluster dashboard
 *  Zero dependencies. Embedded resource of Synx.Telemetry.Backend, served on the
 *  same port as the WebSocket (default ws://<host>:8181/).
 *
 *  Implements the contract in telemetry.md:
 *    · plain packets          -> 60Hz TelemetryData
 *    · type "mapRoute"        -> AC track centerline (fast_lane.ai points, x/y/z/lengthM)
 *    · type "pitLaneRoute"    -> AC pit lane line (same shape as mapRoute)
 *    · type "trackMap"        -> AC track outline FALLBACK (png base64 + scale/offsets),
 *                                 only when fast_lane.ai is missing for the resolved layout
 *    · type "mediaState"      -> Windows GSMTC session
 *    · type "keybindings"     -> { actionId: keyCode }
 *    · type "customActions"   -> { actionId: {sim, band, label, keyCode} }
 *  Client -> server: ClientCommandMessage { type, actionId, ... }
 */
(function () {
  'use strict';

  var CFG = { port: 8181, path: '/', staleMs: 700, reconnectMin: 400, reconnectMax: 6000, traceHz: 30 };

  // Tuş atama (rebind) yalnızca Electron masaüstü uygulamasında etkin: telefon/LAN
  // tarayıcısında fiziksel klavye olmadığı için kısayol dinleme moduna kazara
  // dokunulursa arayüz tıkanır kalır. window.synxDesktop yalnızca Desktop'ın
  // preload'ı tarafından enjekte edilir (bkz. connect-overlay-preload.js).
  var IS_DESKTOP = !!(window.synxDesktop && window.synxDesktop.isDesktop);

  // ---- Istege bagli parola: sunucuda parola ayarliysa telefon/LAN istemcisi bir kez sorar,
  // tarayicinin localStorage'ina kaydeder ve baglanirken "?key=" olarak yollar. Bu PC'deki
  // Desktop penceresi parola SORMAZ. Parola yoksa bu kod hicbir sey yapmaz.
  var ACCESS_KEY_STORE = 'synxAccessKey';
  function accessKey() { try { return localStorage.getItem(ACCESS_KEY_STORE) || ''; } catch (e) { return ''; } }
  function saveAccessKey(k) { try { localStorage.setItem(ACCESS_KEY_STORE, k); } catch (e) {} }
  function withKey(u) {
    var k = accessKey();
    return k ? u + (u.indexOf('?') === -1 ? '?' : '&') + 'key=' + encodeURIComponent(k) : u;
  }
  function wsUrl() { return withKey(wsBase()); }
  function httpBase() { return wsBase().replace(/^ws/, 'http').replace(/^(https?:\/\/[^\/?#]+).*$/, '$1'); }
  function checkAccess(key) {
    return fetch(httpBase() + '/api/auth?key=' + encodeURIComponent(key || ''), { cache: 'no-store' })
      .then(function (r) { return r.json(); })
      .catch(function () { return null; });
  }

  function wsBase() {
    var q = new URLSearchParams(location.search).get('ws');
    if (q) return q;
    if (window.SYNX_WS_URL) return window.SYNX_WS_URL;
    var proto = location.protocol === 'https:' ? 'wss:' : 'ws:';
    var host = location.hostname || 'localhost';
    var port = location.port || CFG.port;
    return proto + '//' + host + ':' + port + CFG.path;
  }

  var CAR_RATIOS   = { '1': 168, '2': 104, '3': 74, '4': 57, '5': 46, '6': 38, 'R': 150, 'N': 0 };
  var TRUCK_RATIOS = { '1': 52, '2': 32, '3': 22, '4': 16, '5': 12, '6': 9, 'R': 48, 'N': 0 };

  var SIMS = [
    { id: 'ac',   label: 'Assetto Corsa', short: 'AC',   accent: '#3f9dff', source: 1 },
    { id: 'ets2', label: 'Euro Truck Simulator 2', short: 'ETS2', accent: '#9184d9', source: 2 }
  ];
  var VIEWS = [
    { id: 'ac-drive', sim: 'ac', label: 'Drive', accent: '#3f9dff', maxSpeed: 320, maxRpm: 8200, redline: 7200, ratios: CAR_RATIOS, idle: 800 },
    { id: 'ac-drift', sim: 'ac', label: 'Drift', accent: '#ef2b45', maxSpeed: 320, maxRpm: 8200, redline: 6600, ratios: CAR_RATIOS, idle: 900 },
    // Etiket burada "Button box" olarak baslar; hic kullanici sayfasi yokken
    // Drive/Drift gibi duz, tekil bir sekmedir. Ilk sayfa eklendigi an
    // updateBoxGroupState() bunu "Tumu"ye cevirip bir grup kapsayicisina
    // tasir (bkz. syncPageViews / boxGroupFor) - asagida sabit "Tumu" YOK.
    { id: 'ac-box',   sim: 'ac', label: 'Button box', accent: '#f5e400', maxSpeed: 320, maxRpm: 8200, redline: 7200, ratios: CAR_RATIOS, idle: 800 },
    { id: 'ets2-drive', sim: 'ets2', label: 'Drive', accent: '#9184d9', maxSpeed: 140, maxRpm: 2500, redline: 1900, ratios: TRUCK_RATIOS, idle: 600 },
    { id: 'ets2-box',   sim: 'ets2', label: 'Button box', accent: '#f5e400', maxSpeed: 140, maxRpm: 2500, redline: 1900, ratios: TRUCK_RATIOS, idle: 600 }
  ];
  var GEARS = ['R', 'N', '1', '2', '3', '4', '5', '6'];

  // ---------------------------------------------------------- action catalog
  //  telemetry.md §5.2 — bands: stepper | latching | momentary | cycle
  var ACTIONS = [
    // Assetto Corsa
    { id: 'AC_TC_MINUS', sim: 'ac', band: 'stepper', label: 'Traction', pair: '-', key: 'F9' },
    { id: 'AC_TC_PLUS', sim: 'ac', band: 'stepper', label: 'Traction', pair: '+', key: 'F10' },
    { id: 'AC_ABS_MINUS', sim: 'ac', band: 'stepper', label: 'ABS', pair: '-', key: 'F7' },
    { id: 'AC_ABS_PLUS', sim: 'ac', band: 'stepper', label: 'ABS', pair: '+', key: 'F8' },
    { id: 'AC_BRAKE_BIAS_MINUS', sim: 'ac', band: 'stepper', label: 'Brake bias', pair: '-', key: 'F5' },
    { id: 'AC_BRAKE_BIAS_PLUS', sim: 'ac', band: 'stepper', label: 'Brake bias', pair: '+', key: 'F6' },
    { id: 'AC_ENGINE_MAP_MINUS', sim: 'ac', band: 'stepper', label: 'Engine map', pair: '-', key: 'F3' },
    { id: 'AC_ENGINE_MAP_PLUS', sim: 'ac', band: 'stepper', label: 'Engine map', pair: '+', key: 'F4' },
    { id: 'AC_PIT_LIMITER', sim: 'ac', band: 'latching', label: 'Pit limiter', key: 'KeyN' },
    { id: 'AC_HEADLIGHTS', sim: 'ac', band: 'latching', label: 'Headlights', key: 'KeyL' },
    { id: 'AC_DRS', sim: 'ac', band: 'latching', label: 'DRS', key: 'KeyR' },
    { id: 'AC_AUTO_CLUTCH', sim: 'ac', band: 'latching', label: 'Auto clutch', key: 'KeyC' },
    { id: 'AC_WIPERS', sim: 'ac', band: 'cycle', label: 'Wipers', key: 'KeyJ', steps: ['OFF', 'INT', 'LOW', 'HIGH'] },
    { id: 'AC_FLASH', sim: 'ac', band: 'momentary', label: 'Flash', key: 'KeyF' },
    { id: 'AC_HORN', sim: 'ac', band: 'momentary', label: 'Horn', key: 'KeyG' },
    { id: 'AC_NEUTRAL', sim: 'ac', band: 'momentary', label: 'Neutral', key: 'Digit0' },
    { id: 'AC_RADIO_HOLD', sim: 'ac', band: 'momentary', label: 'Radio hold', key: 'KeyT' },
    { id: 'AC_CAMERA_CYCLE', sim: 'ac', band: 'momentary', label: 'Camera', key: 'F1' },
    { id: 'AC_RESET_CAR', sim: 'ac', band: 'momentary', label: 'Reset car', key: 'Backspace', hold: 2000 },
    // Euro Truck Simulator 2
    { id: 'ETS2_RETARDER_MINUS', sim: 'ets2', band: 'stepper', label: 'Retarder', pair: '-', key: 'PageDown' },
    { id: 'ETS2_RETARDER_PLUS', sim: 'ets2', band: 'stepper', label: 'Retarder', pair: '+', key: 'PageUp' },
    { id: 'ETS2_CRUISE_MINUS', sim: 'ets2', band: 'stepper', label: 'Cruise', pair: '-', key: 'NumpadSubtract' },
    { id: 'ETS2_CRUISE_PLUS', sim: 'ets2', band: 'stepper', label: 'Cruise', pair: '+', key: 'NumpadAdd' },
    { id: 'ETS2_WIPERS_MINUS', sim: 'ets2', band: 'stepper', label: 'Wipers', pair: '-', key: 'Comma' },
    { id: 'ETS2_WIPERS_PLUS', sim: 'ets2', band: 'stepper', label: 'Wipers', pair: '+', key: 'Period' },
    { id: 'ETS2_CABIN_LIGHT_MINUS', sim: 'ets2', band: 'stepper', label: 'Cabin light', pair: '-', key: 'BracketLeft' },
    { id: 'ETS2_CABIN_LIGHT_PLUS', sim: 'ets2', band: 'stepper', label: 'Cabin light', pair: '+', key: 'BracketRight' },
    { id: 'ETS2_PARK_BRAKE', sim: 'ets2', band: 'latching', label: 'Park brake', key: 'KeyP' },
    { id: 'ETS2_LOW_BEAM', sim: 'ets2', band: 'latching', label: 'Low beam', key: 'KeyL' },
    { id: 'ETS2_HIGH_BEAM', sim: 'ets2', band: 'latching', label: 'High beam', key: 'KeyK' },
    { id: 'ETS2_BEACON', sim: 'ets2', band: 'latching', label: 'Beacon', key: 'KeyO' },
    { id: 'ETS2_DIFF_LOCK', sim: 'ets2', band: 'latching', label: 'Diff lock', key: 'KeyX' },
    { id: 'ETS2_ENGINE', sim: 'ets2', band: 'momentary', label: 'Engine', key: 'KeyE' },
    { id: 'ETS2_AIR_HORN', sim: 'ets2', band: 'momentary', label: 'Air horn', key: 'KeyH' },
    { id: 'ETS2_HAZARD', sim: 'ets2', band: 'momentary', label: 'Hazard', key: 'KeyZ' },
    { id: 'ETS2_TRAILER_ATTACHED', sim: 'ets2', band: 'momentary', label: 'Trailer attach', key: 'KeyY' },
    { id: 'ETS2_GPS_ROUTE_RECALC', sim: 'ets2', band: 'momentary', label: 'GPS recalc', key: 'KeyU' },
    { id: 'ETS2_CAMERA_CYCLE', sim: 'ets2', band: 'momentary', label: 'Camera', key: 'KeyC' }
  ];
  var STEP_DELAY = 380, STEP_RATE = 130;
  var HOLD_CONFIRM_MS = 2000; // ozel momentary tuslarda "basili tutarak onayla" secildiginde kullanilan sabit sure (bkz. AC_RESET_CAR)

  // ---------------------------------------------------------------- state
  var T = {
    source: 0, running: false,
    speed: 0, gearRaw: 0, rpm: 700, maxRpm: 8200, redline: 7200,
    throttle: 0, brake: 0, clutch: 0, handbrake: 0, steer: 0,
    latG: 0, lonG: 0, vehicle: '', location: '',
    worldX: 0, worldZ: 0, heading: 0,
    slip: 0, drifting: false, driftMs: 0, last: null, perf: null,
    // AC-only (bkz. telemetry.md §2.2b) - ETS2'de daima 0 gelir.
    fuel: 0, fuelMax: 0,
    tyreTemp: { fl: 0, fr: 0, rl: 0, rr: 0 },
    tyrePressure: { fl: 0, fr: 0, rl: 0, rr: 0 },
    tyreWear: { fl: 0, fr: 0, rl: 0, rr: 0 },
    damage: { front: 0, rear: 0, left: 0, right: 0, center: 0 },
    tc: 0, abs: 0, bias: 0,
    // ETS2-only (bkz. telemetry.md §2.2d) - AC'de daima 0/false gelir.
    fuelAvgConsumption: 0, fuelRangeKm: 0, fuelWarning: false,
    speedLimit: 0,
    cruiseActive: false, cruiseSpeed: 0,
    retarderLevel: 0, retarderMax: 0,
    airPressure: 0, airPressureWarn: false, airPressureEmerg: false,
    oilPressure: 0, oilPressureWarn: false,
    lights: {
      parking: false, beamLow: false, beamHigh: false, beacon: false,
      brake: false, reverse: false, hazard: false,
      wipers: false, diffLock: false, liftAxle: false, trailerLiftAxle: false
    },
    lightsAuxFront: 0, lightsAuxRoof: 0, lightsDashboard: 0,
    gameTimeMin: 0, jobStartMin: 0, jobFinishMin: 0, jobDeliveredMin: 0,
    restStopMin: 0, jobXp: 0, jobDamage: 0, jobDistanceKm: 0,
    cargoDamage: 0, cargoMass: 0, cargoLoaded: false, specialJob: false,
    oilTemp: 0, waterTemp: 0, waterTempWarn: false,
    batteryVoltage: 0, batteryWarn: false,
    adblue: 0, adblueMax: 0, adblueWarn: false,
    wearEngine: 0, wearTransmission: 0, wearCabin: 0, wearChassis: 0, wearWheels: 0,
    odometerKm: 0, brakeTemp: 0
  };
  var R = { speed: 0, rpm: 700, slip: 0, throttle: 0, brake: 0, clutch: 0, handbrake: 0, steer: 0 };
  var GOT = {};

  var media = { hasSession: false, isPlaying: false, title: '', artist: '', album: '', app: '', art: '', posMs: 0, durMs: 0, at: 0 };
  var trackMap = null;
  var binds = {};
  var latched = {}, cycles = {};

  var UI = {
    view: 'ac-drive', sim: 'ac', profile: VIEWS[0],
    live: false, connState: 'connecting',
    manualAuto: false, manualT: 0, userPicked: 0,
    trace: new Float32Array(180), traceLen: 0, traceAt: 0,
    trail: [], trailAt: 0,
    packetAt: 0, hz: 0, hzWindowStart: 0, hzWindowCount: 0
  };

  // ---------------------------------------------------------------- helpers
  function clamp(v, a, b) { return v < a ? a : (v > b ? b : v); }
  function approach(c, t, r, dt) { return c + (t - c) * (1 - Math.exp(-r * dt)); }
  function num(v) { var n = typeof v === 'number' ? v : parseFloat(v); return isFinite(n) ? n : undefined; }
  function pick(o) {
    for (var i = 1; i < arguments.length; i++) if (o[arguments[i]] !== undefined && o[arguments[i]] !== null) return o[arguments[i]];
    return undefined;
  }
  function gearLabel(g) { return g < 0 ? 'R' : (g === 0 ? 'N' : String(g)); }
  function fmtMs(ms) { return (ms === undefined || ms === null) ? '—' : (ms / 1000).toFixed(2) + ' s'; }
  function fmtSec(ms) { return (ms / 1000).toFixed(1) + ' s'; }
  function fmtM(m) { return m === undefined || m === null ? '—' : (m >= 1000 ? (m / 1000).toFixed(2) + ' km' : Math.round(m) + ' m'); }
  function mmss(ms) { var s = Math.max(0, Math.round(ms / 1000)); return Math.floor(s / 60) + ':' + ('0' + (s % 60)).slice(-2); }
  function keyLabel(code) {
    if (!code) return '—';
    if (code.indexOf('+') !== -1) return code.split('+').map(keyLabelSingle).join('+');
    return keyLabelSingle(code);
  }
  function keyLabelSingle(code) {
    if (code === 'ControlLeft' || code === 'ControlRight') return 'Ctrl';
    if (code === 'ShiftLeft' || code === 'ShiftRight') return 'Shift';
    if (code === 'AltLeft' || code === 'AltRight') return 'Alt';
    if (code === 'MetaLeft' || code === 'MetaRight') return 'Win';
    return code.replace(/^Key/, '').replace(/^Digit/, '').replace(/^Numpad/, 'Num ')
      .replace('Subtract', '−').replace('Add', '+').replace('BracketLeft', '[').replace('BracketRight', ']')
      .replace('Comma', ',').replace('Period', '.');
  }
  var MODIFIER_CODES = {
    ShiftLeft: 1, ShiftRight: 1, ControlLeft: 1, ControlRight: 1,
    AltLeft: 1, AltRight: 1, MetaLeft: 1, MetaRight: 1
  };

  // ---------------------------------------------------------------- payload
  function applyTelemetry(p) {
    var v;
    if ((v = num(pick(p, 'source'))) !== undefined) T.source = v;
    if (pick(p, 'isGameRunning') !== undefined) T.running = !!p.isGameRunning;

    if ((v = num(pick(p, 'speedKmh'))) !== undefined) { T.speed = Math.abs(v); GOT.speed = 1; }
    if ((v = num(pick(p, 'gear'))) !== undefined) { T.gearRaw = Math.round(v); GOT.gear = 1; }
    if ((v = num(pick(p, 'rpmCurrent'))) !== undefined) { T.rpm = Math.max(0, v); GOT.rpm = 1; }
    if ((v = num(pick(p, 'rpmMax'))) !== undefined && v > 500) {
      T.maxRpm = v;
      T.redline = v * (T.source === 2 ? 0.78 : 0.9);
    }
    if ((v = num(pick(p, 'throttle'))) !== undefined) { T.throttle = clamp(v, 0, 1); GOT.throttle = 1; }
    if ((v = num(pick(p, 'brake'))) !== undefined) { T.brake = clamp(v, 0, 1); GOT.brake = 1; }
    if ((v = num(pick(p, 'clutch'))) !== undefined) { T.clutch = clamp(v, 0, 1); GOT.clutch = 1; }
    v = pick(p, 'handbrake', 'handBrake', 'parkBrake', 'parkingBrake', 'isParkBrakeOn');
    if (v !== undefined) { T.handbrake = typeof v === 'boolean' ? (v ? 1 : 0) : clamp(num(v) || 0, 0, 1); GOT.handbrake = 1; }
    if ((v = num(pick(p, 'steerAngleDeg'))) !== undefined) { T.steer = v; GOT.steer = 1; }
    if ((v = num(pick(p, 'lateralG'))) !== undefined) { T.latG = v; GOT.g = 1; }
    if ((v = num(pick(p, 'longitudinalG'))) !== undefined) T.lonG = v;
    if ((v = pick(p, 'vehicleName')) !== undefined) T.vehicle = String(v);
    if ((v = pick(p, 'locationName')) !== undefined) T.location = String(v);
    if ((v = num(pick(p, 'worldX'))) !== undefined) { T.worldX = v; GOT.world = 1; }
    if ((v = num(pick(p, 'worldZ'))) !== undefined) T.worldZ = v;
    if ((v = num(pick(p, 'headingDeg'))) !== undefined) T.heading = v;

    if ((v = num(pick(p, 'slipAngleDeg'))) !== undefined) { T.slip = v; GOT.slip = 1; }
    if (pick(p, 'isDrifting') !== undefined) T.drifting = !!p.isDrifting;
    if ((v = num(pick(p, 'currentDriftDurationMs'))) !== undefined) T.driftMs = v;
    if (p.lastDriftSession !== undefined) T.last = p.lastDriftSession;
    if (p.performance !== undefined) T.perf = p.performance;

    if ((v = num(pick(p, 'fuel'))) !== undefined) T.fuel = v;
    if ((v = num(pick(p, 'fuelMax'))) !== undefined && v > 0) T.fuelMax = v;
    if ((v = num(pick(p, 'tyreTempFl'))) !== undefined) T.tyreTemp.fl = v;
    if ((v = num(pick(p, 'tyreTempFr'))) !== undefined) T.tyreTemp.fr = v;
    if ((v = num(pick(p, 'tyreTempRl'))) !== undefined) T.tyreTemp.rl = v;
    if ((v = num(pick(p, 'tyreTempRr'))) !== undefined) T.tyreTemp.rr = v;
    if ((v = num(pick(p, 'tyrePressureFl'))) !== undefined) T.tyrePressure.fl = v;
    if ((v = num(pick(p, 'tyrePressureFr'))) !== undefined) T.tyrePressure.fr = v;
    if ((v = num(pick(p, 'tyrePressureRl'))) !== undefined) T.tyrePressure.rl = v;
    if ((v = num(pick(p, 'tyrePressureRr'))) !== undefined) T.tyrePressure.rr = v;
    if ((v = num(pick(p, 'tyreWearFl'))) !== undefined) T.tyreWear.fl = v;
    if ((v = num(pick(p, 'tyreWearFr'))) !== undefined) T.tyreWear.fr = v;
    if ((v = num(pick(p, 'tyreWearRl'))) !== undefined) T.tyreWear.rl = v;
    if ((v = num(pick(p, 'tyreWearRr'))) !== undefined) T.tyreWear.rr = v;
    if ((v = num(pick(p, 'damageFront'))) !== undefined) T.damage.front = v;
    if ((v = num(pick(p, 'damageRear'))) !== undefined) T.damage.rear = v;
    if ((v = num(pick(p, 'damageLeft'))) !== undefined) T.damage.left = v;
    if ((v = num(pick(p, 'damageRight'))) !== undefined) T.damage.right = v;
    if ((v = num(pick(p, 'damageCenter'))) !== undefined) T.damage.center = v;
    if ((v = num(pick(p, 'tcLevel'))) !== undefined) T.tc = v;
    if ((v = num(pick(p, 'absLevel'))) !== undefined) T.abs = v;
    if ((v = num(pick(p, 'brakeBias'))) !== undefined) T.bias = v;

    if ((v = num(pick(p, 'fuelAvgConsumption'))) !== undefined) T.fuelAvgConsumption = v;
    if ((v = num(pick(p, 'fuelRangeKm'))) !== undefined) T.fuelRangeKm = v;
    if (pick(p, 'fuelWarning') !== undefined) T.fuelWarning = !!p.fuelWarning;
    if ((v = num(pick(p, 'speedLimitKmh'))) !== undefined) T.speedLimit = v;
    if (pick(p, 'cruiseControlActive') !== undefined) T.cruiseActive = !!p.cruiseControlActive;
    if ((v = num(pick(p, 'cruiseControlSpeedKmh'))) !== undefined) T.cruiseSpeed = v;
    if ((v = num(pick(p, 'retarderLevel'))) !== undefined) T.retarderLevel = v;
    if ((v = num(pick(p, 'retarderMax'))) !== undefined) T.retarderMax = v;
    if ((v = num(pick(p, 'airPressurePsi'))) !== undefined) T.airPressure = v;
    if (pick(p, 'airPressureWarning') !== undefined) T.airPressureWarn = !!p.airPressureWarning;
    if (pick(p, 'airPressureEmergency') !== undefined) T.airPressureEmerg = !!p.airPressureEmergency;
    if ((v = num(pick(p, 'oilPressurePsi'))) !== undefined) T.oilPressure = v;
    if (pick(p, 'oilPressureWarning') !== undefined) T.oilPressureWarn = !!p.oilPressureWarning;
    if (pick(p, 'lightsParking') !== undefined) T.lights.parking = !!p.lightsParking;
    if (pick(p, 'lightsBeamLow') !== undefined) T.lights.beamLow = !!p.lightsBeamLow;
    if (pick(p, 'lightsBeamHigh') !== undefined) T.lights.beamHigh = !!p.lightsBeamHigh;
    if (pick(p, 'lightsBeacon') !== undefined) T.lights.beacon = !!p.lightsBeacon;
    if (pick(p, 'lightsBrake') !== undefined) T.lights.brake = !!p.lightsBrake;
    if (pick(p, 'lightsReverse') !== undefined) T.lights.reverse = !!p.lightsReverse;
    if (pick(p, 'lightsHazard') !== undefined) T.lights.hazard = !!p.lightsHazard;
    if ((v = num(pick(p, 'lightsAuxFront'))) !== undefined) T.lightsAuxFront = v;
    if ((v = num(pick(p, 'lightsAuxRoof'))) !== undefined) T.lightsAuxRoof = v;
    if ((v = num(pick(p, 'lightsDashboard'))) !== undefined) T.lightsDashboard = v;
    if (pick(p, 'wipers') !== undefined) T.lights.wipers = !!p.wipers;
    if (pick(p, 'diffLock') !== undefined) T.lights.diffLock = !!p.diffLock;
    if (pick(p, 'liftAxle') !== undefined) T.lights.liftAxle = !!p.liftAxle;
    if (pick(p, 'trailerLiftAxle') !== undefined) T.lights.trailerLiftAxle = !!p.trailerLiftAxle;
    if ((v = num(pick(p, 'gameTimeMinutes'))) !== undefined) T.gameTimeMin = v;
    if ((v = num(pick(p, 'jobStartingTimeMinutes'))) !== undefined) T.jobStartMin = v;
    if ((v = num(pick(p, 'jobFinishedTimeMinutes'))) !== undefined) T.jobFinishMin = v;
    if ((v = num(pick(p, 'jobDeliveredDeliveryTimeMinutes'))) !== undefined) T.jobDeliveredMin = v;
    if ((v = num(pick(p, 'restStopMinutes'))) !== undefined) T.restStopMin = v;
    if ((v = num(pick(p, 'jobDeliveredEarnedXp'))) !== undefined) T.jobXp = v;
    if ((v = num(pick(p, 'jobDeliveredCargoDamage'))) !== undefined) T.jobDamage = v;
    if ((v = num(pick(p, 'jobDeliveredDistanceKm'))) !== undefined) T.jobDistanceKm = v;
    if ((v = num(pick(p, 'cargoDamage'))) !== undefined) T.cargoDamage = v;
    if ((v = num(pick(p, 'cargoMass'))) !== undefined) T.cargoMass = v;
    if (pick(p, 'isCargoLoaded') !== undefined) T.cargoLoaded = !!p.isCargoLoaded;
    if (pick(p, 'specialJob') !== undefined) T.specialJob = !!p.specialJob;
    if ((v = num(pick(p, 'oilTemperature'))) !== undefined) T.oilTemp = v;
    if ((v = num(pick(p, 'waterTemperature'))) !== undefined) T.waterTemp = v;
    if (pick(p, 'waterTemperatureWarning') !== undefined) T.waterTempWarn = !!p.waterTemperatureWarning;
    if ((v = num(pick(p, 'batteryVoltage'))) !== undefined) T.batteryVoltage = v;
    if (pick(p, 'batteryVoltageWarning') !== undefined) T.batteryWarn = !!p.batteryVoltageWarning;
    if ((v = num(pick(p, 'adblue'))) !== undefined) T.adblue = v;
    if ((v = num(pick(p, 'adblueCapacity'))) !== undefined && v > 0) T.adblueMax = v;
    if (pick(p, 'adblueWarning') !== undefined) T.adblueWarn = !!p.adblueWarning;
    if ((v = num(pick(p, 'wearEngine'))) !== undefined) T.wearEngine = v;
    if ((v = num(pick(p, 'wearTransmission'))) !== undefined) T.wearTransmission = v;
    if ((v = num(pick(p, 'wearCabin'))) !== undefined) T.wearCabin = v;
    if ((v = num(pick(p, 'wearChassis'))) !== undefined) T.wearChassis = v;
    if ((v = num(pick(p, 'wearWheels'))) !== undefined) T.wearWheels = v;
    if ((v = num(pick(p, 'truckOdometerKm'))) !== undefined) T.odometerKm = v;
    if ((v = num(pick(p, 'brakeTemperature'))) !== undefined) T.brakeTemp = v;

    if (Date.now() - UI.userPicked > 8000) followSource();
  }

  function followSource() {
    var want = T.source === 2 ? 'ets2' : (T.source === 1 ? 'ac' : null);
    if (!want || want === UI.sim) return;
    setView(want === 'ac' ? 'ac-drive' : 'ets2-drive', true);
  }

  function applyMedia(m) {
    media.hasSession = !!m.hasSession;
    media.isPlaying = !!m.isPlaying;
    media.title = m.title || '';
    media.artist = m.artist || '';
    media.album = m.album || '';
    media.app = m.sourceApp || '';
    media.art = m.thumbnailDataUrl || '';
    media.posMs = num(m.positionMs) || 0;
    media.durMs = num(m.durationMs) || 0;
    media.at = performance.now();
  }

  // Backend'den (bkz. MapRouteMessage) gelen fast_lane.ai nokta bulutunun kendi sinir
  // kutusundan (bounding box) sabit bir SVG path + olcekleme/merkezleme sinir kutusu
  // uretir - map.png/map.ini YOK, harita dogrudan bu GERCEK surulmus/AI cizgisinden
  // cizilir (bkz. MapRouteMessage dosya-ustu yorumu - X/Z, canli T.worldX/worldZ ile
  // AYNI dunya koordinat sistemindedir).
  var MAP_MARGIN_FRAC = 0.04; // sinir kutusunun her kenarina eklenen pay - cizgi karta tam degmesin
  function boundsFromPoints(xs, zs) {
    var minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
    for (var i = 0; i < xs.length; i++) {
      if (xs[i] < minX) minX = xs[i];
      if (xs[i] > maxX) maxX = xs[i];
      if (zs[i] < minZ) minZ = zs[i];
      if (zs[i] > maxZ) maxZ = zs[i];
    }
    var padX = (maxX - minX) * MAP_MARGIN_FRAC, padZ = (maxZ - minZ) * MAP_MARGIN_FRAC;
    minX -= padX; maxX += padX; minZ -= padZ; maxZ += padZ;
    return { minX: minX, maxX: maxX, minZ: minZ, maxZ: maxZ, spanX: (maxX - minX) || 1, spanZ: (maxZ - minZ) || 1 };
  }
  function pathDFromPoints(xs, zs, bounds) {
    var d = '';
    for (var i = 0; i < xs.length; i++) {
      d += (i === 0 ? 'M' : 'L') + (xs[i] - bounds.minX).toFixed(2) + ',' + (zs[i] - bounds.minZ).toFixed(2) + ' ';
    }
    return d;
  }
  function applyMapRoute(m) {
    if (!m.x || !m.x.length) return;
    trackMap = boundsFromPoints(m.x, m.z);
    trackMap.track = m.track || '';
    els.trackPathSvg.setAttribute('viewBox', '0 0 ' + trackMap.spanX.toFixed(1) + ' ' + trackMap.spanZ.toFixed(1));
    els.trackPathLine.setAttribute('d', pathDFromPoints(m.x, m.z, trackMap));
    els.trackMap.classList.remove('mode-raster');
    els.trackMap.classList.add('has-map', 'mode-vector');
    resetTzoom();
  }
  // map.png/map.ini FALLBACK'i - SADECE secilen duzende fast_lane.ai bulunamadiginda
  // gelir (ör. Shuto Revival Project gibi AI-line'siz touge/highway mod'lari, bkz.
  // TrackMapMessage dosya-ustu yorumu). Sinir kutusu artik backend'de DEGIL, burada
  // (dogrudan) map.ini'nin SCALE_FACTOR/OFFSET degerlerinden hesaplanir - dogru donusum
  // piksel = (worldX + offsetX) / scale'dir (bu proje icinde gercek fast_lane.ai
  // verisiyle map.png uzerine bindirilerek GORSEL olarak dogrulandi); trackMap ayni
  // {minX,maxX,minZ,maxZ,spanX,spanZ} seklini paylastigi icin drawDrive()/mapPathRect()
  // vektorel modla AYNEN calisir, hicbir ek kod dallanmasi gerekmez.
  // Kunos pistleri map.png'yi SEFFAF zeminde parlak BEYAZ cizgiyle cizer - invert(1)+
  // lighten blend bunu guzelce tema rengine cevirir. Bazi mod pistler (ör. Shuto Revival
  // Project) TAMAMEN FARKLI bir konvansiyon kullanir: koyu/orta tonlu RENKLI yollar - bu
  // durumda invert+lighten cizgileri sonuk/gorunmez yapiyordu. Zemin her iki durumda da
  // SEFFAF oldugundan (canvas'ta alfa=0 pikseller HER ZAMAN (0,0,0,0) doner, orijinal
  // "matte" rengi ne olursa olsun - koseleri orneklemek bu yuzden ISE YARAMAZ), bunun
  // yerine cizilen (OPAK) icerigin kendisinin alfa-agirlikli ortalama parlakligini
  // olcuyoruz: Kunos'un beyaz cizgileri ~230+ parlaklikta, Shuto'nun koyu/orta renkli
  // yollari ~70-100 civarinda cikiyor - net bir esik (150) ayirt edilebiliyor.
  function detectMapBackground() {
    try {
      var n = 40; // n x n izgara - sadece koseler degil, TEMSILI bir kesit
      var c = document.createElement('canvas');
      c.width = n; c.height = n;
      var ctx = c.getContext('2d');
      ctx.drawImage(els.trackImg, 0, 0, n, n);
      var d = ctx.getImageData(0, 0, n, n).data;
      var weightedSum = 0, alphaSum = 0;
      for (var i = 0; i < d.length; i += 4) {
        var a = d[i + 3];
        if (a === 0) continue; // seffaf - zemin, olcume katma
        weightedSum += ((d[i] + d[i + 1] + d[i + 2]) / 3) * a;
        alphaSum += a;
      }
      // Opak icerik yoksa (bos/bozuk goruntu) varsayilan (koyu-zemin) filtreyle devam.
      if (alphaSum > 0) {
        els.trackImg.classList.toggle('light-map', (weightedSum / alphaSum) < 150);
      }
    } catch (e) { /* canvas hatasi olursa varsayilan (koyu zemin) filtreyle devam */ }
  }
  function applyTrackMap(m) {
    if (!m.pngBase64) return;
    var w = m.width || 1, h = m.height || 1, scale = m.scale || 1, ox = m.offsetX || 0, oz = m.offsetZ || 0;
    trackMap = {
      minX: -ox, maxX: w * scale - ox, minZ: -oz, maxZ: h * scale - oz,
      spanX: (w * scale) || 1, spanZ: (h * scale) || 1, track: m.track || ''
    };
    els.trackImg.onload = detectMapBackground;
    els.trackImg.src = 'data:image/png;base64,' + m.pngBase64;
    els.pitLanePathLine.setAttribute('d', ''); // raster modda pit cizgisi yok, bkz. applyPitLaneRoute
    els.trackMap.classList.remove('mode-vector');
    els.trackMap.classList.add('has-map', 'mode-raster');
    resetTzoom();
  }
  function applyPitLaneRoute(m) {
    // pit seridi SADECE vektorel (mapRoute) modda anlamli - ana cizginin AYNI sinir
    // kutusuyla (trackMap) hizalanmali, kendi sinir kutusu YOK. Raster (map.png)
    // fallback modunda gosterilmez (bkz. applyTrackMap).
    if (!trackMap || els.trackMap.classList.contains('mode-raster') || !m.x || !m.x.length) {
      els.pitLanePathLine.setAttribute('d', '');
      return;
    }
    els.pitLanePathLine.setAttribute('d', pathDFromPoints(m.x, m.z, trackMap));
  }

  // ---------------------------------------------------------------- socket
  var sock = null, retry = CFG.reconnectMin, retryTimer = 0, manualClose = false;

  function send(msg) {
    if (!sock || sock.readyState !== 1) return false;
    try { sock.send(JSON.stringify(msg)); return true; } catch (e) { return false; }
  }

  // Gecici tani yardimcisi: baglanti neden kesildi/kurulamadi net gorunsun diye
  // (ozellikle DevTools'a erisimin zor oldugu telefon gibi cihazlarda) son
  // close/error bilgisini "Offline" yazisinin yanina basar - bkz. connect().
  var lastCloseInfo = '';

  function setConn(state) {
    if (UI.connState === state) return;
    UI.connState = state;
    UI.live = state === 'live';
    els.status.setAttribute('data-state', state);
    els.statusText.textContent = state === 'live' ? 'Live telemetry' : state === 'connecting' ? 'Connecting…'
      : 'Offline — manual' + (lastCloseInfo ? ' (' + lastCloseInfo + ')' : '');
    document.body.classList.toggle('is-live', UI.live);
    UI.manualAuto = !UI.live;
    if (!UI.live) { UI.hz = 0; UI.hzWindowStart = 0; UI.hzWindowCount = 0; els.statusRate.textContent = ''; }
  }

  var awaitingKey = false;
  var accessGate = null;
  function showAccessPrompt(blocked) {
    awaitingKey = true;
    clearTimeout(retryTimer);
    setConn('offline');
    els.statusText.textContent = 'Password required — Parola gerekli';
    if (!accessGate) {
      accessGate = document.createElement('div');
      accessGate.className = 'access-gate';
      accessGate.innerHTML =
        '<form class="access-card" autocomplete="off">' +
        '<h2>Password required<small>Parola gerekli</small></h2>' +
        '<input type="password" name="pw" maxlength="64" placeholder="Password / Parola" autocomplete="current-password">' +
        '<button type="submit">Connect / Bağlan</button>' +
        '<p class="access-err" role="alert"></p></form>';
      document.body.appendChild(accessGate);
      accessGate.querySelector('form').addEventListener('submit', function (e) {
        e.preventDefault();
        var input = accessGate.querySelector('input');
        var err = accessGate.querySelector('.access-err');
        var key = input.value;
        if (!key) return;
        checkAccess(key).then(function (st) {
          if (st && st.ok) {
            saveAccessKey(key);
            input.value = '';
            err.textContent = '';
            accessGate.style.display = 'none';
            awaitingKey = false;
            retry = CFG.reconnectMin;
            connect();
          } else if (st && st.blocked) {
            err.textContent = 'Too many attempts, wait a minute / Çok fazla deneme, bir dakika bekleyin';
          } else {
            err.textContent = 'Wrong password / Yanlış parola';
            input.select();
          }
        });
      });
    }
    accessGate.querySelector('.access-err').textContent = blocked
      ? 'Too many attempts, wait a minute / Çok fazla deneme, bir dakika bekleyin'
      : (accessKey() ? 'Wrong password / Yanlış parola' : '');
    accessGate.style.display = 'flex';
    accessGate.querySelector('input').focus();
  }

  function connect() {
    clearTimeout(retryTimer);
    manualClose = false;
    var url;
    try { url = wsUrl(); } catch (e) { setConn('offline'); return; }
    if (UI.connState !== 'live') setConn('connecting');
    try { sock = new WebSocket(url); } catch (e) { scheduleRetry(); return; }
    sock.binaryType = 'arraybuffer';
    // Bazi aglarda WS el sikismasi ne acilir ne de bir close/error event'i ile
    // sonuclanir - sessizce sonsuza "connecting" da asili kalabilir (ozellikle
    // ag/middlebox kaynakli sorunlarda). Bu durumu da tanilanabilir kilmak icin
    // makul bir sure sonra kendimiz kapatip nedenini kaydediyoruz.
    var openTimeout = setTimeout(function () {
      if (sock && sock.readyState === 0) {
        lastCloseInfo = 'zaman aşımı — 7 sn içinde açılamadı · ' + url;
        try { sock.close(); } catch (e) {}
      }
    }, 7000);
    var opened = false;
    sock.onopen = function () { opened = true; clearTimeout(openTimeout); retry = CFG.reconnectMin; };

    sock.onmessage = function (ev) {
      var raw = ev.data;
      if (raw instanceof ArrayBuffer) raw = new TextDecoder().decode(raw);
      if (typeof raw !== 'string' || raw.charCodeAt(0) !== 123) return;
      var p;
      try { p = JSON.parse(raw); } catch (e) { return; }

      switch (p.type) {
        case 'mapRoute': applyMapRoute(p); return;
        case 'trackMap': applyTrackMap(p); return;
        case 'pitLaneRoute': applyPitLaneRoute(p); return;
        case 'mediaState': applyMedia(p); return;
        case 'keybindings': binds = p.bindings || p.keybindings || p.data || p; paintBinds(); return;
        case 'customActions': applyCustomActions(p.actions || p.customActions || p.data); return;
        case 'boxLayout': applyBoxLayout(p); return;
        case 'boxPages': applyBoxPages(p.pages || p.data); return;
      }

      var now = performance.now();
      // Ardisik paketler arasindaki ANLIK sureye bakip bunu ustel ortalamayla (EMA)
      // guncellemek, kisa bir ag tikanmasi/tampon (WiFi paket kaybi, sekme arka plana
      // alinmasi vb.) sonrasi birden fazla paket ust uste cok kisa araliklarla teslim
      // edildiginde 1000/cok-kucuk-sure degerlerini katlayarak (compounding) gercekci
      // olmayan devasa Hz degerlerine (ör. 4000) yol aciyordu. Bunun yerine GERCEK
      // duvar-saati penceresi (>=500ms) basina kac paket geldigini sayip oradan
      // ortalama hiz cikariyoruz - ani patlamalar pencere suresine bolunerek sonlanir.
      if (!UI.hzWindowStart) UI.hzWindowStart = now;
      UI.hzWindowCount++;
      var hzWindowMs = now - UI.hzWindowStart;
      if (hzWindowMs >= 500) {
        UI.hz = UI.hzWindowCount / (hzWindowMs / 1000);
        UI.hzWindowStart = now;
        UI.hzWindowCount = 0;
      }
      UI.packetAt = now;
      applyTelemetry(p);
      setConn('live');
    };

    sock.onclose = function (ev) {
      clearTimeout(openTimeout);
      if (!manualClose) {
        lastCloseInfo = 'code ' + ev.code + (ev.reason ? ': ' + ev.reason : '') + ' · ' + url.replace(/([?&]key=)[^&]*/, '$1***');
        if (opened) { scheduleRetry(); return; }
        // Hic acilamadiysa neden parola olabilir (tarayici 401'i gostermez) - sunucuya soralim.
        checkAccess(accessKey()).then(function (st) {
          if (st && st.required && !st.ok) showAccessPrompt(!!st.blocked); else scheduleRetry();
        });
      }
    };
    sock.onerror = function () {
      lastCloseInfo = lastCloseInfo || ('bağlantı hatası · ' + url);
      try { sock.close(); } catch (e) {}
    };
  }

  function scheduleRetry() {
    if (awaitingKey) return;
    setConn('offline');
    // setConn, durum zaten "offline" ise metni GUNCELLEMEZ (bkz. esitlik kontrolu) -
    // ama her yeniden deneme farkli bir lastCloseInfo tasiyabilir, o yuzden burada
    // kosulsuz tazeliyoruz.
    els.statusText.textContent = 'Offline — manual' + (lastCloseInfo ? ' (' + lastCloseInfo + ')' : '');
    clearTimeout(retryTimer);
    retryTimer = setTimeout(connect, retry);
    retry = Math.min(CFG.reconnectMax, retry * 1.8);
  }

  // ---------------------------------------------------------------- dials
  function tickMarkup(max, kind, k) {
    var maj = kind === 'rpm' ? (max <= 3000 ? 500 : 1000) : (max <= 160 ? 20 : 40);
    var step = maj / (kind === 'rpm' ? 5 : 4);
    var ticks = '', nums = '', fs = (11 * k).toFixed(1);
    for (var v = 0; v <= max + 0.001; v += step) {
      var isMaj = Math.abs(v % maj) < 0.001;
      var th = (-135 + (v / max) * 270) * Math.PI / 180;
      var sn = Math.sin(th), cs = Math.cos(th), r1 = isMaj ? 116 : 126;
      ticks += '<line class="tick" x1="' + (200 + sn * r1).toFixed(1) + '" y1="' + (200 - cs * r1).toFixed(1) +
        '" x2="' + (200 + sn * 136).toFixed(1) + '" y2="' + (200 - cs * 136).toFixed(1) +
        '" stroke-width="' + (isMaj ? 2.6 : 1.1) + '" opacity="' + (isMaj ? .75 : .3) + '"/>';
      if (isMaj) {
        var lbl = kind === 'rpm' ? (Math.round(v / 100) / 10) : Math.round(v);
        nums += '<text class="tick-num" style="font-size:' + fs + 'px" x="' + (200 + sn * 108).toFixed(1) +
          '" y="' + (200 - cs * 108).toFixed(1) + '">' + lbl + '</text>';
      }
    }
    return ticks + nums;
  }

  function buildGauge(host) {
    var kind = host.getAttribute('data-kind') === 'rpm' ? 'rpm' : 'speed';
    var size = parseInt(host.getAttribute('data-size'), 10) || 286;
    var max = kind === 'rpm' ? 8200 : (parseInt(host.getAttribute('data-max'), 10) || 320);
    var arc = 'M93.93 306.07 A 150 150 0 1 1 306.07 306.07';
    var uid = 'gg' + Math.random().toString(36).slice(2, 8);
    var k = 400 / size;
    var fUnit = (11 * k).toFixed(1), fCap = (10 * k).toFixed(1), fGear = (22 * k).toFixed(1), fSub = (15 * k).toFixed(1);

    host.innerHTML =
      '<svg class="gauge" viewBox="0 0 400 400" width="' + size + '" height="' + size + '">' +
        '<defs><filter id="' + uid + '" x="-40%" y="-40%" width="180%" height="180%">' +
          '<feGaussianBlur stdDeviation="5" result="b"/><feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>' +
        '</filter></defs>' +
        '<circle class="ring-out" cx="200" cy="200" r="188"/>' +
        '<path class="arc-track" d="' + arc + '"/>' +
        (kind === 'rpm' ? '<path class="arc-zone" d="' + arc + '" pathLength="100" stroke-dasharray="0 100" data-role="zone"/>' : '') +
        '<path class="arc-fill" d="' + arc + '" pathLength="100" stroke-dasharray="0 100" data-role="fill" style="filter:url(#' + uid + ')"/>' +
        '<g data-role="ticks">' + tickMarkup(max, kind, k) + '</g>' +
        '<text class="g-value" x="200" y="176" data-role="value">0</text>' +
        '<g data-role="needle" transform="rotate(-135 200 200)"><path class="needle" d="M200 200 L196 196 L200 54 L204 196 Z" style="filter:url(#' + uid + ')"/></g>' +
        '<circle class="hub" cx="200" cy="200" r="13"/><circle class="hub-dot" cx="200" cy="200" r="4"/>' +
        '<text class="g-unit" style="font-size:' + fUnit + 'px" x="200" y="232">' + (kind === 'rpm' ? 'RPM' : 'KM/H') + '</text>' +
        (kind === 'rpm'
          ? '<text class="g-cap" style="font-size:' + fCap + 'px" x="200" y="252">REDLINE</text>' +
            '<text class="g-sub" style="font-size:' + fSub + 'px" x="200" y="300" data-role="redline">—</text>'
          : '<text class="g-cap" style="font-size:' + fCap + 'px" x="200" y="252">GEAR</text>' +
            '<text class="g-gear" style="font-size:' + fGear + 'px;filter:url(#' + uid + ')" x="200" y="300" data-role="gear">N</text>') +
      '</svg>';

    return {
      kind: kind, max: max, k: k,
      fill: host.querySelector('[data-role="fill"]'),
      zone: host.querySelector('[data-role="zone"]'),
      ticks: host.querySelector('[data-role="ticks"]'),
      needle: host.querySelector('[data-role="needle"]'),
      gear: host.querySelector('[data-role="gear"]'),
      redline: host.querySelector('[data-role="redline"]'),
      value: host.querySelector('[data-role="value"]'),
      last: {}
    };
  }

  function drawDial(g, value, label) {
    var L = g.last, f = clamp(value / g.max, 0, 1), pct = f * 100;
    if (L.pct !== pct) { g.fill.setAttribute('stroke-dasharray', pct.toFixed(2) + ' 100'); L.pct = pct; }
    var rot = -135 + f * 270;
    if (L.rot !== rot) { g.needle.setAttribute('transform', 'rotate(' + rot.toFixed(2) + ' 200 200)'); L.rot = rot; }

    if (g.kind === 'speed') {
      var s = Math.round(value);
      if (L.txt !== s) { g.value.textContent = s; L.txt = s; }
      if (L.gear !== label) { g.gear.textContent = label; L.gear = label; }
    } else {
      if (g.max !== T.maxRpm) { g.max = T.maxRpm; g.ticks.innerHTML = tickMarkup(g.max, 'rpm', g.k); L.zone = null; L.pct = null; }
      var r = Math.round(value / 10) * 10;
      if (L.txt !== r) { g.value.textContent = r; L.txt = r; }
      var over = value > T.redline;
      if (L.over !== over) { g.fill.classList.toggle('over', over); L.over = over; }
      var rs = clamp(T.redline / g.max, 0, 1) * 100;
      if (L.zone !== rs) {
        g.zone.setAttribute('stroke-dasharray', (100 - rs).toFixed(1) + ' 100');
        g.zone.setAttribute('stroke-dashoffset', (-rs).toFixed(1));
        g.redline.textContent = Math.round(T.redline).toLocaleString('tr-TR');
        L.zone = rs;
      }
    }
  }

  // ---------------------------------------------------------------- shifter
  var NODE_POS = { '1': [40, 40], '2': [40, 146], '3': [132, 40], '4': [132, 146], '5': [224, 40], '6': [224, 146], 'N': [132, 93], 'R': [40, 93] };

  function buildShifter(host) {
    var nodes = '';
    GEARS.forEach(function (g) {
      var p = NODE_POS[g];
      nodes += '<g data-gear="' + g + '"><circle class="node" cx="' + p[0] + '" cy="' + p[1] + '" r="15"/>' +
        '<text class="node-label" x="' + p[0] + '" y="' + p[1] + '">' + g + '</text></g>';
    });
    host.innerHTML = '<svg class="shifter" viewBox="0 0 264 186" preserveAspectRatio="xMidYMid meet">' +
      '<g class="gate"><path d="M40 93H224"/><path d="M40 40V146M132 40V146M224 40V146"/></g>' + nodes +
      '<g class="knob" data-role="knob"><circle class="knob-halo" r="11"/><circle class="knob-dot" r="5.5"/></g></svg>';
    return { knob: host.querySelector('[data-role="knob"]'), nodes: host.querySelectorAll('[data-gear]'), last: null };
  }

  function drawShifter(s, gear) {
    if (s.last === gear) return;
    s.last = gear;
    var p = NODE_POS[gear];
    s.knob.style.opacity = p ? '1' : '0';
    if (p) s.knob.setAttribute('transform', 'translate(' + p[0] + ' ' + p[1] + ')');
    for (var i = 0; i < s.nodes.length; i++) {
      var on = s.nodes[i].getAttribute('data-gear') === gear;
      s.nodes[i].firstChild.classList.toggle('on', on);
      s.nodes[i].lastChild.classList.toggle('on', on);
    }
  }

  // ---------------------------------------------------------------- DOM
  var $ = function (id) { return document.getElementById(id); };
  var els = {
    shell: $('shell'), leds: $('leds'), tabs: $('tabs'), subtabs: $('subtabs'),
    status: $('status'), statusText: $('statusText'), statusRate: $('statusRate'),
    slipFill: $('slipFill'), slipCar: $('slipCar'), trace: $('trace'),
    driftPill: $('driftPill'), liveSession: $('liveSession'),
    perfPill: $('perfPill'), perfPillEts2: $('perfPillEts2'),
    steerDrive: $('steerBarDrive'),
    trackMap: $('trackMap'), trackMapStage: $('trackMapStage'), trackImg: $('trackImg'), trackDot: $('trackDot'), trackEmpty: $('trackEmpty'),
    trackPathSvg: $('trackPathSvg'), trackPathLine: $('trackPathLine'), pitLanePathLine: $('pitLanePathLine'),
    trackZoomIn: $('trackZoomIn'), trackZoomOut: $('trackZoomOut'), trackCenter: $('trackCenter'),
    mapGrid: $('mapGrid'), mapTrail: $('mapTrail'), mapCar: $('mapCar'),
    ets2Map: $('ets2Map'), ets2MapCanvas: $('ets2MapCanvas'), ets2MapNote: $('ets2MapNote'), ets2MapControls: $('ets2MapControls'),
    ets2ZoomIn: $('ets2ZoomIn'), ets2ZoomOut: $('ets2ZoomOut'), ets2Center: $('ets2Center')
  };

  var panels = {}, gauges = {}, shifters = {};
  document.querySelectorAll('.panel').forEach(function (p) { panels[p.getAttribute('data-mode')] = p; });
  document.querySelectorAll('[data-gauge]').forEach(function (h) { gauges[h.getAttribute('data-gauge')] = buildGauge(h); });
  document.querySelectorAll('[data-shifter]').forEach(function (h) { shifters[h.getAttribute('data-shifter')] = buildShifter(h); });

  var bindText = {}, bindWidth = {};
  document.querySelectorAll('[data-t]').forEach(function (n) {
    var k = n.getAttribute('data-t'); (bindText[k] || (bindText[k] = [])).push({ n: n, v: null });
  });
  document.querySelectorAll('[data-w]').forEach(function (n) {
    var k = n.getAttribute('data-w'); (bindWidth[k] || (bindWidth[k] = [])).push({ n: n, v: null });
  });
  function setText(k, val) {
    var a = bindText[k]; if (!a) return;
    for (var i = 0; i < a.length; i++) if (a[i].v !== val) { a[i].n.textContent = val; a[i].v = val; }
  }
  function setWidth(k, pct) {
    var a = bindWidth[k]; if (!a) return;
    var s = clamp(pct, 0, 100).toFixed(1) + '%';
    for (var i = 0; i < a.length; i++) if (a[i].v !== s) { a[i].n.style.width = s; a[i].v = s; }
  }
  function setDanger(k, on) {
    var a = bindText[k]; if (!a) return;
    for (var i = 0; i < a.length; i++) a[i].n.classList.toggle('danger', !!on);
  }

  var bindHeight = {};
  document.querySelectorAll('[data-h]').forEach(function (n) {
    var k = n.getAttribute('data-h'); (bindHeight[k] || (bindHeight[k] = [])).push({ n: n, v: null });
  });
  function setHeight(k, pct) {
    var a = bindHeight[k]; if (!a) return;
    var s = clamp(pct, 0, 100).toFixed(1) + '%';
    for (var i = 0; i < a.length; i++) if (a[i].v !== s) { a[i].n.style.height = s; a[i].v = s; }
  }

  var bindArt = {};
  document.querySelectorAll('[data-art]').forEach(function (n) {
    var k = n.getAttribute('data-art'); (bindArt[k] || (bindArt[k] = [])).push({ n: n, v: null });
  });
  function setArt(k, url) {
    var a = bindArt[k]; if (!a) return;
    for (var i = 0; i < a.length; i++) if (a[i].v !== url) {
      a[i].n.style.backgroundImage = url ? 'url("' + url + '")' : '';
      a[i].n.classList.toggle('has-art', !!url);
      a[i].v = url;
    }
  }

  // ---------------------------------------------------------------- pedal traces
  //  one bar chart + one shared 6 s trace for throttle / brake / clutch / handbrake
  var PEDALS = ['throttle', 'brake', 'clutch', 'handbrake'];
  var PED_N = 180, pedBuf = {}, pedLine = {}, pedArea = {}, pedAt = 0;
  PEDALS.forEach(function (c) {
    pedBuf[c] = new Float32Array(PED_N);
    pedLine[c] = document.querySelector('[data-line="' + c + '"]');
    pedArea[c] = document.querySelector('[data-area="' + c + '"]');
  });

  function drawPedals(now) {
    for (var i = 0; i < PEDALS.length; i++) {
      var c = PEDALS[i];
      setText(c + 'Pct', Math.round(R[c] * 100) + '%');
      setWidth(c + 'Pct', R[c] * 100);
    }
    if (now - pedAt < 1000 / CFG.traceHz) return;
    pedAt = now;
    for (var j = 0; j < PEDALS.length; j++) {
      var ch = PEDALS[j], buf = pedBuf[ch];
      buf.copyWithin(0, 1);
      buf[PED_N - 1] = clamp(R[ch], 0, 1);
      if (!pedLine[ch]) continue;
      var pts = '';
      for (var k = 0; k < PED_N; k++) {
        pts += (k / (PED_N - 1) * 240).toFixed(1) + ',' + (53 - buf[k] * 50).toFixed(1) + ' ';
      }
      pedLine[ch].setAttribute('points', pts);
      if (pedArea[ch]) pedArea[ch].setAttribute('points', '0,56 ' + pts + '240,56');
    }
  }

  // map grid (static)
  (function () {
    var d = '';
    for (var x = 0; x <= 620; x += 62) d += 'M' + x + ' 0V404';
    for (var y = 0; y <= 404; y += 67) d += 'M0 ' + y + 'H620';
    els.mapGrid.innerHTML = '<path d="' + d + '"/>';
  })();

  var leds = [];
  for (var i = 0; i < 8; i++) { var el = document.createElement('i'); els.leds.appendChild(el); leds.push({ n: el, on: null }); }

  // ---------------------------------------------------------------- car status (AC only)
  var tyreNodes = {}, tyreState = {};
  document.querySelectorAll('[data-tyre]').forEach(function (n) { tyreNodes[n.getAttribute('data-tyre')] = n; });
  var dmgNodes = {}, dmgState = {};
  document.querySelectorAll('[data-dmg]').forEach(function (n) { dmgNodes[n.getAttribute('data-dmg')] = n; });

  function tyreTempState(c) { return c < 70 ? 'cold' : (c > 100 ? 'hot' : 'opt'); }

  function drawCarStatus() {
    setText('fuelLiters', T.fuelMax ? Math.round(T.fuel) + ' / ' + Math.round(T.fuelMax) + ' L' : Math.round(T.fuel) + ' L');
    setWidth('fuelPct', T.fuelMax ? T.fuel / T.fuelMax * 100 : 0);

    ['fl', 'fr', 'rl', 'rr'].forEach(function (pos) {
      setText('tyreTemp' + pos[0].toUpperCase() + pos[1], Math.round(T.tyreTemp[pos]) + '°');
      setText('tyrePressure' + pos[0].toUpperCase() + pos[1], T.tyrePressure[pos].toFixed(1));
      setText('tyreWear' + pos[0].toUpperCase() + pos[1], Math.round(T.tyreWear[pos]));
      var node = tyreNodes[pos];
      if (node) {
        var st = tyreTempState(T.tyreTemp[pos]);
        if (tyreState[pos] !== st) { node.setAttribute('data-state', st); tyreState[pos] = st; }
      }
    });

    ['front', 'rear', 'left', 'right', 'center'].forEach(function (zone) {
      var node = dmgNodes[zone];
      if (!node) return;
      var damaged = T.damage[zone] > 0.05;
      if (dmgState[zone] !== damaged) { node.classList.toggle('damaged', damaged); node.setAttribute('data-state', damaged ? 'damaged' : 'ok'); dmgState[zone] = damaged; }
    });

    setText('tcPct', T.tc <= 0 ? 'OFF' : Math.round(T.tc * 100) + '%');
    setText('absPct', T.abs <= 0 ? 'OFF' : Math.round(T.abs * 100) + '%');
    setText('biasPct', T.bias ? Math.round(T.bias * 100) + '%F' : '—');
  }

  // ---------------------------------------------------------------- truck status (ETS2 only)
  var lightNodes = {}, lightState = {};
  document.querySelectorAll('[data-light]').forEach(function (n) { lightNodes[n.getAttribute('data-light')] = n; });

  function fmtDurationMin(min) {
    if (min === undefined || min === null || !isFinite(min)) return '—';
    var neg = min < 0, m = Math.round(Math.abs(min));
    return (neg ? '-' : '') + Math.floor(m / 60) + 'h ' + ('0' + (m % 60)).slice(-2) + 'm';
  }

  function drawEts2Status() {
    setText('fuelLiters', T.fuelMax ? Math.round(T.fuel) + ' / ' + Math.round(T.fuelMax) + ' L' : Math.round(T.fuel) + ' L');
    setWidth('fuelPct', T.fuelMax ? T.fuel / T.fuelMax * 100 : 0);
    setText('fuelSub', (T.fuelAvgConsumption * 100).toFixed(1) + ' L/100km · ' + Math.round(T.fuelRangeKm) + ' km range' + (T.fuelWarning ? ' · LOW' : ''));
    setText('adblueLiters', T.adblueMax ? Math.round(T.adblue) + ' / ' + Math.round(T.adblueMax) + ' L' : Math.round(T.adblue) + ' L');
    setWidth('adbluePct', T.adblueMax ? T.adblue / T.adblueMax * 100 : 0);
    setText('speedLimit', T.speedLimit > 0 ? Math.round(T.speedLimit) + ' km/h' : '—');
    setText('cruiseVal', T.cruiseActive ? Math.round(T.cruiseSpeed) + ' km/h' : 'OFF');

    setText('retarderVal', T.retarderMax > 0 ? T.retarderLevel + ' / ' + T.retarderMax : (T.retarderLevel > 0 ? String(T.retarderLevel) : 'OFF'));
    setText('airPressure', Math.round(T.airPressure) + ' psi');
    setText('oilPressure', Math.round(T.oilPressure) + ' psi');

    Object.keys(T.lights).forEach(function (key) {
      var node = lightNodes[key];
      if (!node) return;
      var on = !!T.lights[key];
      if (lightState[key] !== on) { node.setAttribute('data-state', on ? 'on' : 'off'); lightState[key] = on; }
    });
    setText('auxLights', T.lightsAuxFront + ' / ' + T.lightsAuxRoof);
    setText('dashLight', Math.round(T.lightsDashboard * 100) + '%');

    setText('oilTemp', Math.round(T.oilTemp) + '°C');
    setText('waterTemp', Math.round(T.waterTemp) + '°C');
    setText('batteryVoltage', T.batteryVoltage.toFixed(1) + ' V');
    setText('odometer', Math.round(T.odometerKm).toLocaleString() + ' km');
    setText('brakeTemp', Math.round(T.brakeTemp) + '°C');
    setDanger('waterTemp', T.waterTempWarn);
    setDanger('batteryVoltage', T.batteryWarn);
    setDanger('airPressure', T.airPressureWarn || T.airPressureEmerg);
    setDanger('oilPressure', T.oilPressureWarn);
    setDanger('fuelSub', T.fuelWarning);
    setText('wearEngine', Math.round(T.wearEngine * 100) + '%');
    setText('wearTransmission', Math.round(T.wearTransmission * 100) + '%');
    setText('wearCabin', Math.round(T.wearCabin * 100) + '%');
    setText('wearChassis', Math.round(T.wearChassis * 100) + '%');
    setText('wearWheels', Math.round(T.wearWheels * 100) + '%');

    setText('jobSpecial', T.specialJob ? 'SPECIAL' : '');
    setText('cargoInfo', T.cargoLoaded ? Math.round(T.cargoMass).toLocaleString() + ' kg · ' + Math.round(T.cargoDamage * 100) + '% damage' : 'No cargo');
    setText('restStop', T.restStopMin ? fmtDurationMin(T.restStopMin) + (T.restStopMin < 0 ? ' overdue' : '') : '—');
    setText('jobDeadline', T.jobFinishMin > 0 ? fmtDurationMin(T.jobFinishMin - T.gameTimeMin) : '—');
    setText('jobElapsed', T.jobStartMin > 0 ? fmtDurationMin(T.gameTimeMin - T.jobStartMin) : '—');
    setText('lastDelivery', T.jobXp ? T.jobXp + ' XP · ' + Math.round(T.jobDamage * 100) + '% dmg · ' + T.jobDistanceKm.toFixed(1) + ' km' : '—');
  }

  // ---------------------------------------------------------------- button box
  var BOX_STORE = 'synx.box.v1';
  var boxCfg = { labels: {}, hidden: {}, custom: [] };
  try {
    var storedBox = JSON.parse(localStorage.getItem(BOX_STORE) || 'null');
    if (storedBox) {
      boxCfg.labels = storedBox.labels || {};
      boxCfg.hidden = storedBox.hidden || {};
      boxCfg.custom = storedBox.custom || [];
    }
  } catch (e) {}
  function saveBox() { try { localStorage.setItem(BOX_STORE, JSON.stringify(boxCfg)); } catch (e) {} }

  var serverCustom = [];
  var boxEditing = {};
  var draft = { ac: { band: 'latching', label: '', key: null, keyMinus: null, keyPlus: null, steps: null, hold: false, pageLabel: '' }, ets2: { band: 'latching', label: '', key: null, keyMinus: null, keyPlus: null, steps: null, hold: false, pageLabel: '' } };

  // ---- kullanıcı sayfaları (Button Box'ın YANINA eklenen, kullanıcı tanımlı
  // sekmeler) - tamamen sunucu-senkronlu (bkz. applyBoxPages/sendPages), bu
  // tarayıcıda ayrıca bir yerel/optimistic kopyası tutulmaz.
  var boxPagesBySim = { ac: [], ets2: [] };
  var pageEditing = {}; // pageId -> bu sayfanın KENDİ "Edit layout" modu açık mı (bkz. buildPageBox)

  // "Button box" sekmesi + o sim'in kullanıcı sayfaları, Chrome'un sekme grubu
  // mantığına benzer şekilde TEK bir görsel kapsayıcı (pill) içinde durur -
  // Drive/Drift gibi diğer sekmelerden ayrışır. Her sim kendi grubunu alır.
  var boxGroupEls = { ac: null, ets2: null };
  function boxGroupFor(sim) {
    if (boxGroupEls[sim]) return boxGroupEls[sim];
    var g = document.createElement('div');
    g.className = 'subtab-group';
    g.setAttribute('data-boxgroup', sim);
    // Chrome'un sekme grubu mantığı: "BUTTON BOX" tıklanamaz bir grup başlığı,
    // gerçek sekmeler ("Main" + kullanıcı sayfaları) bunun yanında dururlar -
    // bu yüzden "Button box" artık kendisi bir sekme gibi aktif/pasif görünmüyor.
    var label = document.createElement('span');
    label.className = 'subtab-group-label';
    label.textContent = 'Button box';
    g.appendChild(label);
    boxGroupEls[sim] = g;
    return g;
  }

  // Grubun "grup gibi görünme" durumu, o sim'in kullanıcı sayfası olup
  // olmamasına göre değişir: hiç sayfa yokken Drive/Drift gibi düz, tekil bir
  // sekme (çerçevesiz, "Button box" etiketli); ilk sayfa eklenince çerçeve +
  // "BUTTON BOX" başlığı yumuşak bir geçişle belirir ve sekme "Main" olur
  // (bkz. .subtab-group.has-pages / .subtab-group-label CSS geçişleri).
  function updateBoxGroupState(sim) {
    var v = VIEWS.filter(function (x) { return x.id === sim + '-box'; })[0];
    if (!v || !v.node) return;
    var hasPages = (boxPagesBySim[sim] || []).length > 0;
    v.label = hasPages ? 'Main' : 'Button box';
    v.node.textContent = v.label;
    boxGroupFor(sim).classList.toggle('has-pages', hasPages);
  }
  function findPage(sim, id) {
    var list = boxPagesBySim[sim] || [];
    for (var i = 0; i < list.length; i++) if (list[i].id === id) return list[i];
    return null;
  }
  function sendPages(sim) {
    var pages = (boxPagesBySim[sim] || []).map(function (p) { return { id: p.id, label: p.label, tiles: p.tiles }; });
    send({ type: 'savePages', sim: sim, pages: pages });
  }

  function everyAction() {
    // boxCfg.custom, yeni bir ozel tus eklenirken sunucu onayini beklemeden
    // aninda gorunmesi icin tutulan iyimser (optimistic) bir yerel kopyadir.
    // Sunucu ayni id'yi "customActions" yayininda geri gonderdiginde
    // (serverCustom), iki liste de aynı id'yi tasir ve tus iki kere
    // render edilirdi - bu yuzden serverCustom'da zaten olan id'leri
    // boxCfg.custom'dan disarida tutuyoruz.
    var serverIds = {};
    serverCustom.forEach(function (a) { serverIds[a.id] = true; });
    var pendingLocal = boxCfg.custom.filter(function (a) { return !serverIds[a.id]; });
    return ACTIONS.concat(serverCustom, pendingLocal);
  }
  function actionById(id) {
    var all = everyAction();
    for (var i = 0; i < all.length; i++) if (all[i].id === id) return all[i];
    return null;
  }
  function esc(s) { return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;'); }
  // Sunucudan gelen kimlikler HTML ozniteliklerine yazildigindan yalnizca guvenli karakterlere izin verilir.
  function safeId(s) { return typeof s === 'string' && /^[A-Za-z0-9_-]{1,64}$/.test(s); }

  function actionsFor(sim) {
    return everyAction().filter(function (a) { return a.sim === sim; }).map(function (a) {
      var o = {}; for (var k in a) o[k] = a[k];
      if (boxCfg.labels[a.id]) o.label = boxCfg.labels[a.id];
      o.hidden = !!boxCfg.hidden[a.id];
      return o;
    });
  }

  function bandTitle(b) {
    return b === 'stepper' ? 'Stepper · hold to repeat'
      : b === 'latching' ? 'Latching · tap to toggle'
      : b === 'cycle' ? 'Cycle · tap to step'
      : 'Momentary · active while held';
  }

  function keyChip(a) {
    if (!IS_DESKTOP) {
      return '<span class="keychip locked" title="Key rebinding is only available from the desktop app">' +
        '<span data-key="' + a.id + '">' + esc(keyLabel(a.key)) + '</span></span>';
    }
    return '<span class="keychip" role="button" tabindex="0" data-rebind="' + a.id + '" title="Rebind">' +
      '<span data-key="' + a.id + '">' + esc(keyLabel(a.key)) + '</span></span>';
  }

  var CROSS = '<svg class="ico" viewBox="0 0 24 24"><path d="M6 6l12 12M18 6 6 18"/></svg>';

  // Built-in (ActionCatalog) tuslar icin de custom tuslar gibi tek, kalici bir
  // "sil" dugmesi: tiklaninca tus bu tarayicidan geri donusumsuz kalkar (bkz.
  // asagidaki data-del tikla-handler'i ve buildBox'taki hidden filtresi).
  function editRow(ids, label) {
    return '<span class="tile-edit">' +
      '<input class="ed-name" type="text" data-rename="' + ids + '" value="' + esc(label) + '" aria-label="Label">' +
      '<button class="ed-btn ed-del" type="button" data-del="' + ids + '" title="Delete tile" aria-label="Delete tile">' + CROSS + '</button>' +
      '</span>';
  }

  var EXPORT_ICO = '<svg class="ico" viewBox="0 0 24 24"><path d="M12 3v10"/><path d="M8 9l4 4 4-4"/><path d="M5 19h14"/></svg>';
  var IMPORT_ICO = '<svg class="ico" viewBox="0 0 24 24"><path d="M12 13V3"/><path d="M8 7l4-4 4 4"/><path d="M5 19h14"/></svg>';

  function editHeader(sim, editing) {
    // Dışa/İçe aktar TÜM yapılandırmayı (her iki sim + sayfalar) kapsar - bu
    // yüzden hangi sim'in "Edit layout" panelinden tıklandığı önemli değil.
    // Kompakt ikon butonlar olarak, "Save & close" ile aynı grupta, ona
    // bitişik dururlar (bkz. .box-head-actions) - metin etiketleri yerine
    // title tooltip'iyle erişilebilirlik korunur.
    var backupBtns = editing
      ? '<button class="boxbtn boxbtn-icon" type="button" data-exportcfg="1" title="Export — download the full layout as JSON" aria-label="Export">' + EXPORT_ICO + '</button>' +
        '<label class="boxbtn boxbtn-icon" data-importlabel="1" title="Import — restore a previously exported JSON file" aria-label="Import">' + IMPORT_ICO +
        '<input type="file" accept="application/json" data-importfile="1" style="display:none"></label>'
      : '';
    return '<div class="box-head">' +
      '<span class="label">Button box · ' + (sim === 'ac' ? 'Assetto Corsa' : 'Euro Truck Simulator 2') + '</span>' +
      '<div class="box-head-actions">' +
        backupBtns +
        '<button class="boxbtn' + (editing ? ' on' : '') + '" type="button" data-boxedit="' + sim + '">' +
          (editing
            ? '<svg class="ico" viewBox="0 0 24 24"><path d="M5 13l4 4L19 7"/></svg>Save &amp; close'
            : '<svg class="ico" viewBox="0 0 24 24"><path d="M4 20h4l10-10-4-4L4 16z"/><path d="M14 6l4 4"/></svg>Edit layout') +
        '</button>' +
      '</div></div>';
  }

  function editBand(sim, targetPageId) {
    var d = draft[sim];
    var bands = [['latching', 'Latching'], ['momentary', 'Momentary'], ['stepper', 'Stepper'], ['cycle', 'Cycle']];
    var keyAttrs = IS_DESKTOP ? '' : ' disabled title="Key rebinding is only available from the desktop app"';
    var newKeyAttr = IS_DESKTOP ? ' data-newkey="' + sim + '"' : '';
    var keys = d.band === 'stepper'
      ? '<button class="keycap" type="button"' + newKeyAttr + ' data-slot="keyMinus"' + keyAttrs + '>− ' + (d.keyMinus ? keyLabel(d.keyMinus) : 'key') + '</button>' +
        '<button class="keycap" type="button"' + newKeyAttr + ' data-slot="keyPlus"' + keyAttrs + '>+ ' + (d.keyPlus ? keyLabel(d.keyPlus) : 'key') + '</button>'
      : '<button class="keycap" type="button"' + newKeyAttr + ' data-slot="key"' + keyAttrs + '>' + (d.key ? keyLabel(d.key) : 'Set key') + '</button>';
    var stepsField = d.band === 'cycle'
      ? '<input class="ed-name wide" type="text" data-newsteps="' + sim + '" value="' + esc((d.steps || []).join(', ')) + '" placeholder="Steps, comma-separated (e.g. OFF, LOW, HIGH)">'
      : '';
    var holdField = d.band === 'momentary'
      ? '<label class="ed-check"><input type="checkbox" data-newhold="' + sim + '"' + (d.hold ? ' checked' : '') + '> Hold to confirm (2 s, e.g. reset car)</label>'
      : '';
    return '<section class="band band-edit">' +
      '<h3>Edit · new tile</h3>' +
      '<div class="newact">' +
        '<input class="ed-name wide" type="text" data-newlabel="' + sim + '" value="' + esc(d.label) + '" placeholder="Tile label">' +
        '<div class="seg">' +
          bands.map(function (b) {
            return '<button class="seg-opt' + (d.band === b[0] ? ' on' : '') + '" type="button" data-bandopt="' + b[0] + '" data-sim="' + sim + '">' + b[1] + '</button>';
          }).join('') +
        '</div>' + keys + stepsField + holdField +
        '<button class="boxbtn boxbtn-accent" type="button" data-newadd="' + sim + '"' + (targetPageId ? ' data-targetpage="' + targetPageId + '"' : '') + '>Add tile</button>' +
      '</div>' +
      '<p class="sub">Stepper tiles take two keys — one per direction. Cycle tiles need at least two comma-separated steps. Labels, keys and hidden tiles persist on this device and are pushed to the backend as they change.</p>' +
      '</section>';
  }

  // Kullanıcı sayfaları: mevcut tuşlardan seçilmiş, adlandırılmış alt kümeler -
  // Button Box'ın YANINA eklenen ek sekmeler olarak görünür (bkz. syncPageViews,
  // buildPageBox). Bu bölüm sadece sayfa OLUŞTURMA/SİLME içindir - bir sayfanın
  // hangi tuşları göstereceğini seçmek/yeni tuş eklemek artık sayfanın KENDİ
  // "Edit layout" modunda yapılır (bkz. buildPageBox), burada tekrarlanmaz.
  function editPages(sim) {
    var pages = boxPagesBySim[sim] || [];
    var rows = pages.map(function (pg) {
      return '<div class="pagerow">' +
        '<span class="ed-name pagerow-label">' + esc(pg.label) + '</span>' +
        '<span class="pagecount">' + pg.tiles.length + ' keys</span>' +
        '<button class="ed-btn ed-del" type="button" data-pagedel="' + pg.id + '" data-sim="' + sim + '" title="Delete page">' + CROSS + '</button>' +
        '</div>';
    }).join('');
    return '<section class="band band-edit">' +
      '<h3>My Pages</h3>' +
      rows +
      '<div class="newact">' +
        '<input class="ed-name wide" type="text" data-newpagelabel="' + sim + '" value="' + esc(draft[sim].pageLabel || '') + '" placeholder="New page name (e.g. Race day)">' +
        '<button class="boxbtn boxbtn-accent" type="button" data-newpage="' + sim + '">Add page</button>' +
      '</div>' +
      '<p class="sub">A page is an ordered subset of the keys above; it shows up as its own tab next to "Button box" in the top menu and syncs to every device. Open a page and use its own "Edit layout" to choose which keys it shows or add new ones.</p>' +
      '</section>';
  }

  // Bir tuş listesini (list) stepper/latching+cycle/momentary bantlarına
  // gruplayıp HTML'e döker - hem ana Button Box'ın kendisi (buildBox, TÜM
  // tuşlar + isteğe bağlı edit satırları) hem de kullanıcı sayfaları
  // (buildPageBox, sadece sayfaya seçilmiş tuşlar, hiç edit satırı olmadan)
  // tarafından paylaşılır.
  function emptyBandHtml() { return '<p class="sub band-empty">No keys yet</p>'; }

  // alwaysShow: kullanıcı sayfalarında (buildPageBox) üç bandın da hep ayni
  // standart iskeletle gelmesi icin - bos bir bant "hic render etme" yerine
  // basligiyla birlikte bos bir yer tutucu gosterir. Ana Button Box (buildBox)
  // bu davranisi kullanmaz, bos bantlari hala hic gostermez.
  // showEditRow: satır başına yeniden adlandır/sil/gizle denetimleri (editRow)
  // gösterilsin mi - varsayılan olarak "editing" ile aynıdır (ana Button Box'ın
  // her zamanki davranışı). Sayfalar (buildPageBox) editing=true iken tuşları
  // YİNE non-interactive yapmak ister (yanlışlıkla oyuna komut gitmesin) ama
  // editRow'u HİÇ göstermez - bir tuşu sayfadan kaldırmak checklist'ten olur,
  // global rename/hide/delete değildir - bu yüzden bu ikisi ayrı parametreler.
  function renderBandSections(list, editing, alwaysShow, showEditRow) {
    if (showEditRow === undefined) showEditRow = editing;
    var T0 = editing ? '<div' : '<button', T1 = editing ? '</div>' : '</button>', TY = editing ? '' : ' type="button"';
    // edit affordances exist only in edit mode — a nested <button> inside a tile <button>
    // would be re-parented by the parser and leak out of the tile
    var er = showEditRow ? editRow : function () { return ''; };
    var html = '';

    // stepper: group the -/+ pairs by label
    var pairs = {}, order = [];
    list.filter(function (a) { return a.band === 'stepper'; }).forEach(function (a) {
      if (!pairs[a.label]) { pairs[a.label] = {}; order.push(a.label); }
      pairs[a.label][a.pair] = a;
    });
    var stepperHtml = '';
    order.forEach(function (lbl) {
      var m = pairs[lbl]['-'], p = pairs[lbl]['+'];
      if (!m || !p) return;
      stepperHtml += '<div class="tile tile-step">' +
        '<div class="tile-head"><span class="tile-label">' + esc(lbl) + '</span></div>' +
        '<div class="step-row">' +
          '<button class="stepbtn" type="button" data-act="' + m.id + '" data-band="stepper"><span class="rep"></span>−</button>' +
          '<button class="stepbtn" type="button" data-act="' + p.id + '" data-band="stepper"><span class="rep"></span>+</button>' +
        '</div>' +
        '<div class="tile-keys">' + keyChip(m) + keyChip(p) + '</div>' +
        er(m.id + ',' + p.id, lbl) + '</div>';
    });
    if (stepperHtml || alwaysShow) html += '<section class="band"><h3>' + bandTitle('stepper') + '</h3><div class="tiles">' + (stepperHtml || emptyBandHtml()) + '</div></section>';

    var latch = list.filter(function (a) { return a.band === 'latching'; }).map(function (a) {
      return T0 + ' class="tile tile-latch' + (latched[a.id] ? ' on' : '') + '"' + TY + ' data-act="' + a.id + '" data-band="latching">' +
        '<span class="tile-label">' + esc(a.label) + '</span>' +
        '<span class="onoff" data-state="' + a.id + '">' + (latched[a.id] ? 'ON' : 'OFF') + '</span>' +
        keyChip(a) + er(a.id, a.label) + T1;
    }).join('');
    var cyc = list.filter(function (a) { return a.band === 'cycle'; }).map(function (a) {
      var at = cycles[a.id] || 0;
      var dots = a.steps.map(function (s, i) { return '<i' + (i <= at && at > 0 ? ' class="on"' : '') + '></i>'; }).join('');
      return T0 + ' class="tile tile-cycle' + (at > 0 ? ' on' : '') + '"' + TY + ' data-act="' + a.id + '" data-band="cycle">' +
        '<span class="tile-label">' + esc(a.label) + '</span>' +
        '<span class="cyc-val" data-state="' + a.id + '">' + esc(a.steps[at]) + '</span>' +
        '<span class="cyc-dots" data-dots="' + a.id + '">' + dots + '</span>' +
        keyChip(a) + er(a.id, a.label) + T1;
    }).join('');
    if (latch || cyc || alwaysShow) html += '<section class="band"><h3>' + bandTitle('latching') + ' &nbsp;·&nbsp; ' + bandTitle('cycle') + '</h3><div class="tiles">' + (latch + cyc || emptyBandHtml()) + '</div></section>';

    var mom = list.filter(function (a) { return a.band === 'momentary'; }).map(function (a) {
      if (a.hold) {
        return T0 + ' class="tile tile-hold"' + TY + ' data-act="' + a.id + '" data-band="hold" data-hold="' + a.hold + '">' +
          '<svg class="holdring" viewBox="0 0 44 44"><circle cx="22" cy="22" r="19" class="hr-track"/>' +
          '<circle cx="22" cy="22" r="19" class="hr-fill" data-ring="' + a.id + '" pathLength="100" stroke-dasharray="0 100"/></svg>' +
          '<span class="tile-label">' + esc(a.label) + '</span>' +
          '<span class="hold-hint">hold 2 s</span>' + keyChip(a) + er(a.id, a.label) + T1;
      }
      return T0 + ' class="tile tile-mom"' + TY + ' data-act="' + a.id + '" data-band="momentary">' +
        '<span class="tile-label">' + esc(a.label) + '</span>' + keyChip(a) + er(a.id, a.label) + T1;
    }).join('');
    if (mom || alwaysShow) html += '<section class="band"><h3>' + bandTitle('momentary') + '</h3><div class="tiles">' + (mom || emptyBandHtml()) + '</div></section>';

    return html;
  }

  function buildBox(host) {
    var sim = host.getAttribute('data-box');
    var editing = !!boxEditing[sim];
    // Silinen (hidden=true) tuslar kalicidir: normal modda da, edit modunda da
    // hicbir zaman geri gosterilmez - "editing ||" istisnasi kasitli olarak yok.
    var list = actionsFor(sim).filter(function (a) { return !a.hidden; });
    host.classList.toggle('editing', editing);
    var html = editHeader(sim, editing) + (editing ? editBand(sim) + editPages(sim) : '');
    html += renderBandSections(list, editing);
    host.innerHTML = html;
  }

  // Kullanıcının olusturdugu bir Button Box SAYFASI: ayni tuslarin, o sayfaya
  // secilmis bir alt kumesi - duzenleme (rename/hide/delete/custom ekleme)
  // HER ZAMAN ana "Button box" gorunumunden yapilir, burada sadece goruntuleme +
  // dokunma/basili tutma vardir (renderBandSections zaten global data-act/
  // data-band delegasyonuyla calisiyor, ekstra kablolamaya gerek yok).
  // Bir sayfanın KENDİ "Edit layout" modu içeriği: mevcut (built-in + özel)
  // tuşlardan hangilerinin bu sayfada göründüğünü seçen onay kutulu liste -
  // ana Button Box'taki editRow (rename/hide/delete) ile KARIŞTIRILMAMALI:
  // burada bir tuşu kaldırmak sadece bu sayfadan kaldırır, tuşu global olarak
  // silmez/gizlemez (bkz. data-pagetile click handler).
  function editPageTiles(sim, page) {
    var tiles = actionsFor(sim).filter(function (a) { return !a.hidden; });
    return '<section class="band band-edit"><h3>Keys on this page</h3><div class="pagetiles">' +
      tiles.map(function (a) {
        var checked = page.tiles.indexOf(a.id) >= 0;
        return '<label class="pagetile-row"><input type="checkbox" data-pagetile="' + page.id + '" data-tileid="' + a.id + '" data-sim="' + sim + '"' + (checked ? ' checked' : '') + '> ' + esc(a.label) + '</label>';
      }).join('') + '</div></section>';
  }

  function buildPageBox(host) {
    var pageId = host.getAttribute('data-page');
    var sim = host.getAttribute('data-sim');
    var page = findPage(sim, pageId);
    if (!page) { host.innerHTML = ''; return; }
    var editing = !!pageEditing[pageId];
    host.classList.toggle('editing', editing);
    var tileSet = {};
    (page.tiles || []).forEach(function (id) { tileSet[id] = true; });
    var list = actionsFor(sim).filter(function (a) { return !a.hidden && tileSet[a.id]; });

    var html = '<div class="box-head">' +
      (editing
        ? '<input class="ed-name" type="text" data-pagerename="' + pageId + '" data-sim="' + sim + '" value="' + esc(page.label) + '" aria-label="Page name">'
        : '<span class="label">' + esc(page.label) + '</span>') +
      '<div class="box-head-actions">' +
        (editing ? '<button class="ed-btn ed-del" type="button" data-pagedel="' + pageId + '" data-sim="' + sim + '" title="Delete page">' + CROSS + '</button>' : '') +
        '<button class="boxbtn' + (editing ? ' on' : '') + '" type="button" data-pageedit="' + pageId + '">' +
          (editing
            ? '<svg class="ico" viewBox="0 0 24 24"><path d="M5 13l4 4L19 7"/></svg>Save &amp; close'
            : '<svg class="ico" viewBox="0 0 24 24"><path d="M4 20h4l10-10-4-4L4 16z"/><path d="M14 6l4 4"/></svg>Edit layout') +
        '</button>' +
      '</div></div>';

    if (editing) html += editBand(sim, pageId) + editPageTiles(sim, page);

    // Sayfalar her zaman standart 3 bant iskeletiyle gelir (bkz. renderBandSections'ın
    // alwaysShow parametresi) - hiç tuş atanmamış bir bant, o bant hiç yokmuş gibi
    // gizlenmek yerine "No keys yet" yer tutucusuyla gösterilir. Düzenlerken tuşlar
    // (ana Button Box'ta oldugu gibi) yanlışlıkla oyuna komut gitmesin diye
    // dokunulamaz olur, ama editRow (rename/hide/delete) HİÇ gösterilmez.
    html += renderBandSections(list, editing, true, false);
    host.innerHTML = html;
  }

  function rebuildBoxes() {
    document.querySelectorAll('[data-box]').forEach(buildBox);
    document.querySelectorAll('[data-page]').forEach(buildPageBox);
    paintBinds();
  }
  function applyBoxLayout(data) {
    // Sunucu artik etiket/gizleme (silme) tercihlerini de TUM cihazlar icin
    // ortak tutuyor (bkz. Input.BoxLayoutStore + CommandDispatcher.BroadcastBoxLayout) -
    // gelen anlik goruntu bu tarayicinin yerel kopyasinin yerini tamamen alir
    // (serverCustom'un customActions icin yaptigi gibi), sonra localStorage'a
    // onbellek olarak yazilir.
    boxCfg.labels = (data && data.labels) || {};
    boxCfg.hidden = {};
    ((data && data.hidden) || []).forEach(function (id) { boxCfg.hidden[id] = true; });
    saveBox();
    rebuildBoxes();
  }
  function applyBoxPages(list) {
    var bySim = { ac: [], ets2: [] };
    (list || []).filter(function (pg) { return pg && safeId(pg.id); }).forEach(function (pg) {
      var sim = pg.sim === 'ets2' ? 'ets2' : 'ac';
      bySim[sim].push({ id: pg.id, label: pg.label || pg.id, tiles: (pg.tiles || []).filter(safeId) });
    });
    boxPagesBySim = bySim;
    syncPageViews();
    rebuildBoxes();
  }

  // Kullanıcı sayfalarını (VIEWS/subtabs/panels) mevcut boxPagesBySim ile
  // eşitler: silinmiş sayfaların sekme+panelini kaldırır, yeni sayfalar için
  // sekme+panel oluşturur, yeniden adlandırılanların etiketini günceller.
  // Mevcut sabit görünümlere (Drive/Drift/Button box) HİÇ dokunmaz - onlar
  // index.html'de zaten var, burada sadece kullanıcı sayfaları eklenir/kaldırılır.
  function syncPageViews() {
    var stage = document.querySelector('main.stage');
    var activeId = UI.view, fallbackSim = null;

    for (var i = VIEWS.length - 1; i >= 0; i--) {
      var v = VIEWS[i];
      if (!v.isPage || findPage(v.sim, v.pageId)) continue;
      if (v.node && v.node.parentNode) v.node.parentNode.removeChild(v.node);
      var panelNode = panels[v.id];
      if (panelNode && panelNode.parentNode) panelNode.parentNode.removeChild(panelNode);
      delete panels[v.id];
      VIEWS.splice(i, 1);
      if (activeId === v.id) fallbackSim = v.sim;
    }

    ['ac', 'ets2'].forEach(function (sim) {
      var boxView = VIEWS.filter(function (x) { return x.id === sim + '-box'; })[0];
      (boxPagesBySim[sim] || []).forEach(function (pg) {
        var viewId = 'page-' + pg.id;
        var v = VIEWS.filter(function (x) { return x.id === viewId; })[0];
        if (!v) {
          v = {
            id: viewId, sim: sim, label: pg.label, isPage: true, pageId: pg.id,
            accent: boxView.accent, maxSpeed: boxView.maxSpeed, maxRpm: boxView.maxRpm,
            redline: boxView.redline, ratios: boxView.ratios, idle: boxView.idle
          };
          VIEWS.push(v);

          var btn = document.createElement('button');
          btn.type = 'button';
          btn.className = 'subtab';
          btn.textContent = pg.label;
          btn.onclick = function () { UI.userPicked = Date.now(); setView(viewId); };
          v.node = btn;
          boxGroupFor(sim).appendChild(btn);

          var section = document.createElement('section');
          section.className = 'panel panel-box';
          section.setAttribute('data-mode', viewId);
          var host = document.createElement('div');
          host.className = 'bbox';
          host.setAttribute('data-page', pg.id);
          host.setAttribute('data-sim', sim);
          section.appendChild(host);
          stage.appendChild(section);
          panels[viewId] = section;
        } else {
          v.label = pg.label;
          if (v.node) v.node.textContent = pg.label;
        }
      });
    });

    updateBoxGroupState('ac');
    updateBoxGroupState('ets2');
    if (fallbackSim) setView(fallbackSim + '-box');
  }
  function applyCustomActions(map) {
    serverCustom = Object.keys(map || {}).filter(safeId).map(function (id) {
      var v = map[id] || {};
      return {
        id: id,
        sim: (v.sim === 2 || v.sim === 'ets2') ? 'ets2' : 'ac',
        band: ['latching', 'momentary', 'stepper', 'cycle'].indexOf(v.band) >= 0 ? v.band : 'momentary',
        pair: v.pair, steps: Array.isArray(v.steps) ? v.steps.map(String) : v.steps, hold: v.holdMs || undefined,
        label: v.label || id,
        key: v.keyCode || '',
        custom: true, server: true
      };
    });
    // Sunucu artik bu id'leri resmi olarak biliyor - yerel iyimser kopyalarini
    // temizleyelim ki boxCfg.custom localStorage'da sonsuza kadar birikmesin.
    var confirmedIds = {};
    serverCustom.forEach(function (a) { confirmedIds[a.id] = true; });
    var before = boxCfg.custom.length;
    boxCfg.custom = boxCfg.custom.filter(function (a) { return !confirmedIds[a.id]; });
    if (boxCfg.custom.length !== before) saveBox();
    rebuildBoxes();
  }
  document.querySelectorAll('[data-box]').forEach(buildBox);

  function paintBinds() {
    everyAction().forEach(function (a) {
      var code = binds[a.id] || a.key;
      document.querySelectorAll('[data-key="' + a.id + '"]').forEach(function (n) { n.textContent = keyLabel(code); });
    });
  }
  paintBinds();

  // ---- layout editing ----
  function isEditing(node) { var b = node.closest('.bbox'); return !!(b && b.classList.contains('editing')); }

  document.addEventListener('input', function (e) {
    var nl = e.target.closest('[data-newlabel]');
    if (nl) { draft[nl.getAttribute('data-newlabel')].label = nl.value; nl.classList.remove('need'); return; }
    var ns = e.target.closest('[data-newsteps]');
    if (ns) {
      draft[ns.getAttribute('data-newsteps')].steps = ns.value.split(',').map(function (s) { return s.trim(); }).filter(Boolean);
      ns.classList.remove('need');
      return;
    }
    var npl = e.target.closest('[data-newpagelabel]');
    if (npl) { draft[npl.getAttribute('data-newpagelabel')].pageLabel = npl.value; return; }
    var pgn = e.target.closest('[data-pagerename]');
    if (pgn) {
      var pg = findPage(pgn.getAttribute('data-sim'), pgn.getAttribute('data-pagerename'));
      if (pg) { pg.label = pgn.value; sendPages(pgn.getAttribute('data-sim')); syncPageViews(); }
      return;
    }
    var inp = e.target.closest('[data-rename]');
    if (!inp) return;
    var ids = inp.getAttribute('data-rename').split(',');
    var label = inp.value;
    ids.forEach(function (id) {
      boxCfg.labels[id] = label;
      var a = actionById(id);
      if (a && a.custom) {
        send({ type: 'saveCustomAction', actionId: id, sim: a.sim, band: a.band, pair: a.pair, steps: a.steps, holdMs: a.hold, label: label, keyCode: binds[id] || a.key });
      }
    });
    saveBox();
    var tile = inp.closest('.tile');
    var lbl = tile && tile.querySelector('.tile-label');
    if (lbl) lbl.textContent = label;
  });

  document.addEventListener('change', function (e) {
    var fileInp = e.target.closest('[data-importfile]');
    if (fileInp && fileInp.files && fileInp.files[0]) {
      importConfig(fileInp.files[0]);
      fileInp.value = '';
      return;
    }
    var holdChk = e.target.closest('[data-newhold]');
    if (holdChk) { draft[holdChk.getAttribute('data-newhold')].hold = holdChk.checked; return; }
  });

  document.addEventListener('click', function (e) {
    var tog = e.target.closest('[data-boxedit]');
    if (tog) {
      var sim = tog.getAttribute('data-boxedit');
      if (boxEditing[sim]) saveLayout(sim);
      boxEditing[sim] = !boxEditing[sim];
      buildBox(document.querySelector('[data-box="' + sim + '"]'));
      paintBinds();
      if (!boxEditing[sim]) flashSaved(sim);
      return;
    }
    var delBtn = e.target.closest('[data-del]');
    if (delBtn) {
      e.preventDefault(); e.stopPropagation();
      delBtn.getAttribute('data-del').split(',').forEach(function (id) {
        var a = actionById(id);
        delete boxCfg.labels[id];
        if (a && a.custom) {
          // Ozel tus: sunucudaki kayittan da kalici olarak siliniyor, tum
          // istemcilere customActions yayiniyla yansir.
          boxCfg.custom = boxCfg.custom.filter(function (x) { return x.id !== id; });
          send({ type: 'deleteCustomAction', actionId: id });
        } else {
          // Built-in (ActionCatalog) tus: ActionCatalog'dan gercekten
          // silinemez, ama bu tarayicida kalici ve geri donusumsuz olarak
          // gizlenir (buildBox'taki hidden filtresi editing modunda da
          // uygulanir - bkz. yukarida).
          boxCfg.hidden[id] = true;
          send({ type: 'setActionVisible', actionId: id, visible: false });
        }
      });
      saveBox(); rebuildBoxes();
      return;
    }
    var bandOpt = e.target.closest('[data-bandopt]');
    if (bandOpt) {
      var bsim = bandOpt.getAttribute('data-sim');
      draft[bsim].band = bandOpt.getAttribute('data-bandopt');
      var bandHost = bandOpt.closest('[data-box],[data-page]');
      if (bandHost) { if (bandHost.hasAttribute('data-box')) buildBox(bandHost); else buildPageBox(bandHost); }
      paintBinds();
      return;
    }
    var keyBtn = e.target.closest('[data-newkey]');
    if (keyBtn) {
      newKeyCap = { sim: keyBtn.getAttribute('data-newkey'), slot: keyBtn.getAttribute('data-slot') || 'key', btn: keyBtn };
      comboKeys = [];
      keyBtn.classList.add('listening');
      keyBtn.textContent = 'press…';
      return;
    }
    var addBtn = e.target.closest('[data-newadd]');
    if (addBtn) {
      var addHost = addBtn.closest('[data-box],[data-page]');
      addCustom(addHost, addBtn.getAttribute('data-newadd'), addBtn.getAttribute('data-targetpage') || null);
      return;
    }
    var exportBtn = e.target.closest('[data-exportcfg]');
    if (exportBtn) { exportConfig(); return; }

    var pageEditBtn = e.target.closest('[data-pageedit]');
    if (pageEditBtn) {
      var peId = pageEditBtn.getAttribute('data-pageedit');
      pageEditing[peId] = !pageEditing[peId];
      buildPageBox(pageEditBtn.closest('[data-page]'));
      paintBinds();
      return;
    }
    var pageDelBtn = e.target.closest('[data-pagedel]');
    if (pageDelBtn) {
      e.preventDefault(); e.stopPropagation();
      var pdSim = pageDelBtn.getAttribute('data-sim'), pdId = pageDelBtn.getAttribute('data-pagedel');
      boxPagesBySim[pdSim] = (boxPagesBySim[pdSim] || []).filter(function (p) { return p.id !== pdId; });
      delete pageEditing[pdId];
      sendPages(pdSim);
      syncPageViews();
      buildBox(document.querySelector('[data-box="' + pdSim + '"]'));
      return;
    }
    var newPageBtn = e.target.closest('[data-newpage]');
    if (newPageBtn) {
      var npSim = newPageBtn.getAttribute('data-newpage');
      var npLabel = (draft[npSim].pageLabel || '').trim();
      var npHost = newPageBtn.closest('[data-box]');
      var npInput = npHost.querySelector('[data-newpagelabel]');
      if (!npLabel) { if (npInput) { npInput.classList.add('need'); npInput.focus(); } return; }
      var stamp = Date.now().toString(36).toUpperCase().slice(-5);
      boxPagesBySim[npSim] = (boxPagesBySim[npSim] || []).concat([{ id: 'PAGE_' + npSim.toUpperCase() + '_' + stamp, label: npLabel, tiles: [] }]);
      draft[npSim].pageLabel = '';
      sendPages(npSim);
      syncPageViews();
      buildBox(npHost);
      return;
    }
    var pageTileBox = e.target.closest('[data-pagetile]');
    if (pageTileBox && pageTileBox.tagName === 'INPUT') {
      var ptPageId = pageTileBox.getAttribute('data-pagetile'), ptTileId = pageTileBox.getAttribute('data-tileid');
      var ptSim = pageTileBox.getAttribute('data-sim');
      var ptPage = findPage(ptSim, ptPageId);
      if (ptPage) {
        var idx = ptPage.tiles.indexOf(ptTileId);
        if (pageTileBox.checked && idx < 0) ptPage.tiles.push(ptTileId);
        else if (!pageTileBox.checked && idx >= 0) ptPage.tiles.splice(idx, 1);
        sendPages(ptSim);
        rebuildBoxes();
      }
      return;
    }
  });

  var newKeyCap = null;

  function saveLayout(sim) {
    saveBox();
    var custom = boxCfg.custom.filter(function (a) { return a.sim === sim; }).map(function (a) {
      return { actionId: a.id, band: a.band, pair: a.pair, label: a.label, keyCode: binds[a.id] || a.key, steps: a.steps, holdMs: a.hold };
    });
    var labels = {}, hidden = [];
    actionsFor(sim).forEach(function (a) {
      if (boxCfg.labels[a.id]) labels[a.id] = boxCfg.labels[a.id];
      if (a.hidden) hidden.push(a.id);
    });
    send({ type: 'saveBoxLayout', sim: sim, labels: labels, hidden: hidden, custom: custom });
  }

  function flashSaved(sim) {
    var btn = document.querySelector('[data-box="' + sim + '"] [data-boxedit]');
    if (!btn) return;
    var html = btn.innerHTML;
    btn.classList.add('saved');
    btn.innerHTML = '<svg class="ico" viewBox="0 0 24 24"><path d="M5 13l4 4L19 7"/></svg>Layout saved';
    setTimeout(function () { btn.classList.remove('saved'); btn.innerHTML = html; }, 1600);
  }

  // ---- tam yapılandırma dışa/içe aktarma (JSON dosyası) ----
  // Sunucu zaten HER ŞEYİ (özel tuşlar, etiket/gizleme, kullanıcı sayfaları)
  // kalıcı ve cihazlar-arası senkron tutuyor (bkz. applyCustomActions/
  // applyBoxLayout/applyBoxPages) - dışa aktarma bu durumun bir JSON
  // anlık görüntüsünü indirir, içe aktarma da aynı "save*" mesajlarını
  // (saveCustomAction/saveBoxLayout/savePages) tekrar oynatarak sunucuya
  // geri yazar. Böylece backend'de YENİ bir kod yoluna gerek kalmadı.
  function exportConfig() {
    var customList = everyAction().filter(function (a) { return a.custom; }).map(function (a) {
      return { id: a.id, sim: a.sim, band: a.band, pair: a.pair, steps: a.steps, label: a.label, keyCode: binds[a.id] || a.key, holdMs: a.hold };
    });
    var pages = (boxPagesBySim.ac || []).map(function (p) { return { id: p.id, sim: 'ac', label: p.label, tiles: p.tiles }; })
      .concat((boxPagesBySim.ets2 || []).map(function (p) { return { id: p.id, sim: 'ets2', label: p.label, tiles: p.tiles }; }));
    var payload = {
      type: 'synxButtonBoxExport',
      version: 1,
      exportedAt: new Date().toISOString(),
      customActions: customList,
      boxLayout: { labels: boxCfg.labels, hidden: Object.keys(boxCfg.hidden).filter(function (id) { return boxCfg.hidden[id]; }) },
      pages: pages
    };
    var blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json' });
    var url = URL.createObjectURL(blob);
    var a = document.createElement('a');
    a.href = url;
    a.download = 'synx-buttonbox-' + new Date().toISOString().slice(0, 10) + '.json';
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    setTimeout(function () { URL.revokeObjectURL(url); }, 2000);
  }

  function importConfig(file) {
    var reader = new FileReader();
    reader.onload = function () {
      var data;
      try { data = JSON.parse(reader.result); } catch (e) { alert('Invalid JSON file.'); return; }
      if (!data || data.type !== 'synxButtonBoxExport') { alert('This is not a Synx Button Box backup file.'); return; }
      if (!confirm('The imported file will REPLACE the current Button Box layout (custom keys, labels, hidden items, pages) on ALL devices. Continue?')) return;

      var simById = {};
      ACTIONS.forEach(function (a) { simById[a.id] = a.sim; });
      (data.customActions || []).forEach(function (a) { simById[a.id] = a.sim; });

      (data.customActions || []).forEach(function (a) {
        send({ type: 'saveCustomAction', actionId: a.id, sim: a.sim, band: a.band, pair: a.pair, label: a.label, keyCode: a.keyCode, steps: a.steps, holdMs: a.holdMs });
      });

      var labels = (data.boxLayout && data.boxLayout.labels) || {};
      var hiddenAll = (data.boxLayout && data.boxLayout.hidden) || [];
      var pagesBySim = { ac: [], ets2: [] };
      (data.pages || []).forEach(function (p) {
        var sim = p.sim === 'ets2' ? 'ets2' : 'ac';
        pagesBySim[sim].push({ id: p.id, label: p.label, tiles: p.tiles || [] });
      });
      ['ac', 'ets2'].forEach(function (sim) {
        var hidden = hiddenAll.filter(function (id) { return simById[id] === sim; });
        send({ type: 'saveBoxLayout', sim: sim, labels: labels, hidden: hidden, custom: [] });
        send({ type: 'savePages', sim: sim, pages: pagesBySim[sim] });
      });

      alert('Layout imported.');
    };
    reader.readAsText(file);
  }

  function addCustom(host, sim, targetPageId) {
    var inp = host.querySelector('[data-newlabel]');
    var d = draft[sim];
    var label = (inp.value || '').trim();
    if (!label) { inp.classList.add('need'); inp.focus(); return; }
    var stamp = Date.now().toString(36).toUpperCase().slice(-5);
    var base = 'CUSTOM_' + sim.toUpperCase() + '_' + stamp;
    var made = [];
    if (d.band === 'stepper') {
      var missing = host.querySelectorAll('[data-slot="keyMinus"],[data-slot="keyPlus"]');
      if (!d.keyMinus || !d.keyPlus) {
        missing.forEach(function (n) { if (!d[n.getAttribute('data-slot')]) n.classList.add('need'); });
        return;
      }
      made.push({ id: base + '_M', sim: sim, band: 'stepper', label: label, pair: '-', key: d.keyMinus, custom: true });
      made.push({ id: base + '_P', sim: sim, band: 'stepper', label: label, pair: '+', key: d.keyPlus, custom: true });
      d.keyMinus = null; d.keyPlus = null;
    } else if (d.band === 'cycle') {
      if (!d.key) { host.querySelector('[data-slot="key"]').classList.add('need'); return; }
      var steps = (d.steps || []).filter(Boolean);
      if (steps.length < 2) { host.querySelector('[data-newsteps]').classList.add('need'); return; }
      made.push({ id: base, sim: sim, band: 'cycle', label: label, key: d.key, steps: steps, custom: true });
      d.key = null; d.steps = null;
    } else {
      if (!d.key) { host.querySelector('[data-slot="key"]').classList.add('need'); return; }
      var hold = d.band === 'momentary' && d.hold ? HOLD_CONFIRM_MS : undefined;
      made.push({ id: base, sim: sim, band: d.band, label: label, key: d.key, hold: hold, custom: true });
      d.key = null; d.hold = false;
    }
    made.forEach(function (a) {
      boxCfg.custom.push(a);
      send({ type: 'saveCustomAction', actionId: a.id, sim: sim, band: a.band, pair: a.pair, label: label, keyCode: a.key, steps: a.steps, holdMs: a.hold });
      if (targetPageId) {
        var pg = findPage(sim, targetPageId);
        if (pg) pg.tiles.push(a.id);
      }
    });
    if (targetPageId) sendPages(sim);
    d.label = '';
    saveBox();
    rebuildBoxes();
  }

  // ---- button box interaction ----
  var repeatTimers = {};
  function startRepeat(id, btn) {
    send({ type: 'buttonDown', actionId: id });
    btn.classList.add('held');
    var t = { delay: 0, tick: 0 };
    t.delay = setTimeout(function () {
      btn.classList.add('repeating');
      t.tick = setInterval(function () { btn.classList.toggle('flash'); }, STEP_RATE);
    }, STEP_DELAY);
    repeatTimers[id] = t;
  }
  function stopRepeat(id, btn) {
    var t = repeatTimers[id];
    if (t) { clearTimeout(t.delay); clearInterval(t.tick); delete repeatTimers[id]; }
    btn.classList.remove('held', 'repeating', 'flash');
    send({ type: 'buttonUp', actionId: id });
  }

  var holdState = null;
  function holdFrame(now) {
    if (!holdState) return;
    var p = clamp((now - holdState.t0) / holdState.dur, 0, 1);
    holdState.ring.setAttribute('stroke-dasharray', (p * 100).toFixed(1) + ' 100');
    if (p >= 1) {
      send({ type: 'tap', actionId: holdState.id });
      holdState.btn.classList.add('confirmed');
      var b = holdState.btn, r = holdState.ring;
      setTimeout(function () { b.classList.remove('confirmed', 'held'); r.setAttribute('stroke-dasharray', '0 100'); }, 450);
      holdState = null;
      return;
    }
    requestAnimationFrame(holdFrame);
  }
  function cancelHold() {
    if (!holdState) return;
    holdState.btn.classList.remove('held');
    holdState.ring.setAttribute('stroke-dasharray', '0 100');
    holdState = null;
  }

  document.addEventListener('pointerdown', function (e) {
    var btn = e.target.closest('[data-act]');
    if (!btn || isEditing(btn)) return;
    var id = btn.getAttribute('data-act'), band = btn.getAttribute('data-band');
    if (band === 'stepper') { e.preventDefault(); btn.setPointerCapture(e.pointerId); startRepeat(id, btn); }
    else if (band === 'momentary') { e.preventDefault(); btn.setPointerCapture(e.pointerId); btn.classList.add('held'); send({ type: 'buttonDown', actionId: id }); }
    else if (band === 'hold') {
      e.preventDefault();
      btn.setPointerCapture(e.pointerId);
      btn.classList.add('held');
      holdState = { id: id, btn: btn, ring: btn.querySelector('[data-ring]'), t0: performance.now(), dur: +btn.getAttribute('data-hold') };
      requestAnimationFrame(holdFrame);
    }
  });

  document.addEventListener('pointerup', function (e) {
    var btn = e.target.closest('[data-act]');
    if (!btn) { cancelHold(); return; }
    if (isEditing(btn)) return;
    var id = btn.getAttribute('data-act'), band = btn.getAttribute('data-band');
    if (band === 'stepper') stopRepeat(id, btn);
    else if (band === 'momentary') { btn.classList.remove('held'); send({ type: 'buttonUp', actionId: id }); }
    else if (band === 'hold') cancelHold();
  });
  document.addEventListener('pointercancel', function () { cancelHold(); });

  document.addEventListener('click', function (e) {
    var chip = e.target.closest('[data-rebind]');
    if (chip) { e.stopPropagation(); beginRebind(chip.getAttribute('data-rebind'), chip); return; }
    var btn = e.target.closest('[data-act]');
    if (!btn || isEditing(btn)) return;
    var id = btn.getAttribute('data-act'), band = btn.getAttribute('data-band');
    if (band === 'latching') {
      latched[id] = !latched[id];
      btn.classList.toggle('on', latched[id]);
      var s = btn.querySelector('[data-state]');
      if (s) s.textContent = latched[id] ? 'ON' : 'OFF';
      send({ type: 'tap', actionId: id });
    } else if (band === 'cycle') {
      var a = actionById(id);
      if (!a || !a.steps) return;
      cycles[id] = ((cycles[id] || 0) + 1) % a.steps.length;
      btn.querySelector('[data-state]').textContent = a.steps[cycles[id]];
      btn.classList.toggle('on', cycles[id] > 0);
      var dots = btn.querySelectorAll('[data-dots] i');
      for (var i = 0; i < dots.length; i++) dots[i].classList.toggle('on', i <= cycles[id]);
      send({ type: 'tap', actionId: id });
    }
  });

  var rebinding = null;
  // Kisayol atarken basili tutulan tum fiziksel tuslari (ör. Ctrl+Shift+T) siraya
  // gore biriktirir - modifier'lar (Ctrl/Shift/Alt/Win) tek basina hicbir seyi
  // sonlandirmaz, ilk modifier-OLMAYAN tus basildiginda kombinasyon "+" ile
  // birlestirilip gonderilir (bkz. backend VirtualKeyCodes.TryGetVks - AYNI
  // formati bekler). Escape her zaman iptal eder, kombinasyonun bir parcasi olmaz.
  var comboKeys = [];
  document.addEventListener('keydown', function (e) {
    if (rebinding || (e.key !== 'Enter' && e.key !== ' ')) return;
    var chip = e.target.closest && e.target.closest('[data-rebind]');
    if (!chip) return;
    e.preventDefault();
    beginRebind(chip.getAttribute('data-rebind'), chip);
  });
  function beginRebind(id, chip) {
    if (rebinding) rebinding.chip.classList.remove('listening');
    rebinding = { id: id, chip: chip };
    comboKeys = [];
    chip.classList.add('listening');
    chip.firstElementChild.textContent = 'press…';
  }
  function comboPreview() { return comboKeys.length ? comboKeys.map(keyLabel).join('+') + '…' : 'press…'; }
  window.addEventListener('keydown', function (e) {
    if (newKeyCap) {
      e.preventDefault();
      var dr = draft[newKeyCap.sim], slot = newKeyCap.slot;
      var pfx = slot === 'keyMinus' ? '− ' : slot === 'keyPlus' ? '+ ' : '';
      if (e.code === 'Escape') {
        newKeyCap.btn.classList.remove('listening', 'need');
        newKeyCap.btn.textContent = dr[slot] ? pfx + keyLabel(dr[slot]) : (pfx ? pfx + 'key' : 'Set key');
        newKeyCap = null;
        comboKeys = [];
        return;
      }
      if (MODIFIER_CODES[e.code]) {
        if (comboKeys.indexOf(e.code) === -1) comboKeys.push(e.code);
        newKeyCap.btn.textContent = pfx + comboPreview();
        return;
      }
      comboKeys.push(e.code);
      dr[slot] = comboKeys.join('+');
      newKeyCap.btn.classList.remove('listening', 'need');
      newKeyCap.btn.textContent = pfx + keyLabel(dr[slot]);
      newKeyCap = null;
      comboKeys = [];
      return;
    }
    if (!rebinding) return;
    e.preventDefault();
    if (e.code === 'Escape') {
      rebinding.chip.classList.remove('listening');
      rebinding = null;
      comboKeys = [];
      paintBinds();
      return;
    }
    if (MODIFIER_CODES[e.code]) {
      if (comboKeys.indexOf(e.code) === -1) comboKeys.push(e.code);
      rebinding.chip.firstElementChild.textContent = comboPreview();
      return;
    }
    comboKeys.push(e.code);
    var code = comboKeys.join('+');
    binds[rebinding.id] = code;
    send({ type: 'rebind', actionId: rebinding.id, keyCode: code });
    rebinding.chip.classList.remove('listening');
    rebinding = null;
    comboKeys = [];
    paintBinds();
  });
  window.addEventListener('keyup', function (e) {
    if ((!rebinding && !newKeyCap) || !MODIFIER_CODES[e.code]) return;
    var idx = comboKeys.indexOf(e.code);
    if (idx === -1) return;
    comboKeys.splice(idx, 1);
    if (rebinding) rebinding.chip.firstElementChild.textContent = comboPreview();
    else if (newKeyCap) {
      var slot2 = newKeyCap.slot, pfx2 = slot2 === 'keyMinus' ? '− ' : slot2 === 'keyPlus' ? '+ ' : '';
      newKeyCap.btn.textContent = pfx2 + comboPreview();
    }
  });

  // ---------------------------------------------------------------- media ctl
  document.addEventListener('click', function (e) {
    var b = e.target.closest('[data-media]');
    if (!b) return;
    var act = b.getAttribute('data-media');
    if (act === 'toggle') act = media.isPlaying ? 'mediaPause' : 'mediaPlay';
    send({ type: act, actionId: 'MEDIA' });
  });

  // ---------------------------------------------------------------- track map pan/zoom
  // x/y/k/theta describe the stage transform: translate(x,y) scale(k) rotate(theta),
  // pivoted at (px,py) via transform-origin -- so px/py/theta only move while "follow"
  // is on (heading-up nav mode); they freeze the instant the user grabs the map, which
  // is what lets a plain drag stay a plain screen-space drag even mid-rotation.
  var tzoom = { k: 1, x: 0, y: 0, theta: 0, px: 0, py: 0, follow: false };
  var TZOOM_MIN = 1, TZOOM_MAX = 6;
  // AC's raw headingDeg is 180 degrees off from the track-map image's world-Z axis
  // (a car facing what the map draws as "south" reports as heading 0/north) -- this
  // corrects it for both the marker's static rotation and follow mode's map spin.
  var MAP_HEADING_OFFSET = 180;
  var carLocal = null; // car's current unrotated position in trackMap-viewport px, or null offline

  function applyTzoom() {
    els.trackMapStage.style.transformOrigin = tzoom.px.toFixed(1) + 'px ' + tzoom.py.toFixed(1) + 'px';
    els.trackMapStage.style.transform =
      'translate(' + tzoom.x.toFixed(1) + 'px,' + tzoom.y.toFixed(1) + 'px) scale(' + tzoom.k.toFixed(3) + ') rotate(' + tzoom.theta.toFixed(2) + 'deg)';
  }

  function clampTzoom() {
    var w = els.trackMap.clientWidth, h = els.trackMap.clientHeight;
    if (tzoom.theta === 0 && tzoom.px === 0 && tzoom.py === 0) {
      if (tzoom.k <= 1) {
        // TZOOM_MIN (k=1) == mapPathRect()'in "sigdir" (object-fit:contain) olceginin
        // TA KENDISI - bu seviyede haritanin TAMAMI zaten gorunur/ortalanmis durumda,
        // surukleme icin bir sey KAZANILMAZ. x/y'yi burada KESIN 0'a kilitlemek, "zoom
        // out" (TZOOM_MIN'e donmek) HER ZAMAN haritanin tamamini gosterir garantisi
        // verir - eskiden bu dal k=1 icin zaten (kazayla) 0'a sabitliyordu, sadece k>1
        // durumunda YANLISLIKLA da sabit kaliyordu (asagidaki asil hataydi).
        tzoom.x = 0; tzoom.y = 0;
      } else {
        // k>1 (zoomlanmis): resim artik konteynirdan BUYUK, kenarlarin disina
        // tasmayacak sekilde [w-w*k, 0] araliginda serbestce surukle - "merkeze al"
        // butonuna basmadan da calisir (eski hata: bu dal her zaman k===1'in
        // formulunu kullaniyordu, k>1 icin de yanlislikla sifira yakin bir araliga
        // sikisiyordu cunku px/py hep 0 kaliyordu).
        tzoom.x = clamp(tzoom.x, w - w * tzoom.k, 0);
        tzoom.y = clamp(tzoom.y, h - h * tzoom.k, 0);
      }
    } else {
      // exact edge-fit isn't solvable in general once the map is rotated around an
      // off-corner pivot -- just keep the pan from drifting arbitrarily far away
      var slack = Math.max(w, h) * tzoom.k;
      tzoom.x = clamp(tzoom.x, -slack, slack);
      tzoom.y = clamp(tzoom.y, -slack, slack);
    }
  }

  // the map <svg> uses viewBox + preserveAspectRatio="xMidYMid meet" (SVG's native
  // object-fit:contain equivalent) inside els.trackMap, so unless the container's aspect
  // ratio happens to match the track path's own bounding-box aspect, it's letterboxed
  // (centered, with blank bars on two sides) rather than filling the box edge to edge --
  // carLocal must be computed against that SAME letterboxed rect (mirroring the SVG's own
  // fit math) or the marker drifts off the actual drawn line.
  function mapPathRect() {
    var w = els.trackMap.clientWidth, h = els.trackMap.clientHeight;
    if (!trackMap || !trackMap.spanX || !trackMap.spanZ) return { x0: 0, y0: 0, w: w, h: h };
    var pathAspect = trackMap.spanX / trackMap.spanZ, boxAspect = w / h;
    var dw, dh;
    if (pathAspect > boxAspect) { dw = w; dh = w / pathAspect; }
    else { dh = h; dw = h * pathAspect; }
    return { x0: (w - dw) / 2, y0: (h - dh) / 2, w: dw, h: dh };
  }

  // maps a point in the stage's own (unrotated) px space to its current on-screen
  // px position, using the same translate/scale/rotate/pivot the CSS transform uses
  function localToScreen(px, py) {
    var rad = tzoom.theta * Math.PI / 180, cos = Math.cos(rad), sin = Math.sin(rad);
    var dx = px - tzoom.px, dy = py - tzoom.py;
    var rx = dx * cos - dy * sin, ry = dx * sin + dy * cos;
    return { x: tzoom.px + rx * tzoom.k + tzoom.x, y: tzoom.py + ry * tzoom.k + tzoom.y };
  }

  function zoomAt(cx, cy, factor) {
    var k0 = tzoom.k, k1 = clamp(k0 * factor, TZOOM_MIN, TZOOM_MAX);
    if (k1 === k0) return;
    var ax = cx - tzoom.px, ay = cy - tzoom.py;
    tzoom.x = ax - (ax - tzoom.x) * (k1 / k0);
    tzoom.y = ay - (ay - tzoom.y) * (k1 / k0);
    tzoom.k = k1;
    clampTzoom();
    applyTzoom();
  }

  function stopFollow() {
    if (!tzoom.follow) return;
    tzoom.follow = false;
    // theta/px/py, followTick() tarafindan (harita donuk/pivotlu iken) ayarlanmisti -
    // bunlar sifirlanmadan birakilirsa clampTzoom() "duz/pivotsuz" dalini (theta===0)
    // BIR DAHA HIC yakalayamaz: harita kalici olarak eski donuk aciya/pivota takili
    // kalir, bu da "zoom out haritayi tam gostersin" kilidini ve normal kenar-farkinda
    // (edge-aware) surukleme sinirlarini devre disi birakir. Manuel surukleme/zoom,
    // takip modundan devraldiginda haritayi noturel (kuzey-yukari, ortalanmis) goruntuye
    // dondurmek dogru UX'tir (coğu navigasyon uygulamasinin davranisi gibi).
    tzoom.theta = 0; tzoom.px = 0; tzoom.py = 0;
    clampTzoom();
    applyTzoom();
    els.trackCenter.classList.remove('active');
  }

  function resetTzoom() {
    tzoom.k = 1; tzoom.x = 0; tzoom.y = 0; tzoom.theta = 0; tzoom.px = 0; tzoom.py = 0;
    stopFollow();
    applyTzoom();
  }

  // heading-up nav tick: pivots+rotates the map so the car sits dead-center and its
  // real heading points straight up on screen; keeps the current zoom level
  function followTick() {
    if (!carLocal) return false;
    var w = els.trackMap.clientWidth, h = els.trackMap.clientHeight;
    tzoom.px = carLocal.x; tzoom.py = carLocal.y;
    tzoom.theta = -((T.heading || 0) + MAP_HEADING_OFFSET);
    tzoom.x = w / 2 - tzoom.px;
    tzoom.y = h / 2 - tzoom.py;
    applyTzoom();
    return true;
  }

  // toggled by the "center" button: snaps into heading-up follow mode, which then
  // re-centers every frame (see drawDrive) until the user drags the map or it goes offline
  function toggleFollow() {
    if (tzoom.follow) { stopFollow(); return; }
    if (!followTick()) return;
    tzoom.follow = true;
    els.trackCenter.classList.add('active');
  }

  els.trackZoomIn.onclick = function () {
    var r = els.trackMap.getBoundingClientRect();
    zoomAt(r.width / 2, r.height / 2, 1.4);
  };
  els.trackZoomOut.onclick = function () {
    var r = els.trackMap.getBoundingClientRect();
    zoomAt(r.width / 2, r.height / 2, 1 / 1.4);
  };
  els.trackCenter.onclick = toggleFollow;

  els.trackMap.addEventListener('wheel', function (e) {
    if (!els.trackMap.classList.contains('has-map')) return;
    e.preventDefault();
    var r = els.trackMap.getBoundingClientRect();
    zoomAt(e.clientX - r.left, e.clientY - r.top, e.deltaY < 0 ? 1.15 : 1 / 1.15);
  }, { passive: false });

  var tdrag = null;
  els.trackMap.addEventListener('pointerdown', function (e) {
    if (!els.trackMap.classList.contains('has-map')) return;
    if (e.target.closest('.trackmap-btn')) return;
    stopFollow();
    tdrag = { id: e.pointerId, x: e.clientX, y: e.clientY };
    els.trackMap.setPointerCapture(e.pointerId);
    els.trackMap.classList.add('grabbing');
  });
  els.trackMap.addEventListener('pointermove', function (e) {
    if (!tdrag || e.pointerId !== tdrag.id) return;
    var dx = e.clientX - tdrag.x, dy = e.clientY - tdrag.y;
    tdrag.x = e.clientX; tdrag.y = e.clientY;
    tzoom.x += dx; tzoom.y += dy;
    clampTzoom();
    applyTzoom();
  });
  function endTrackDrag(e) {
    if (!tdrag || (e.pointerId !== undefined && e.pointerId !== tdrag.id)) return;
    tdrag = null;
    els.trackMap.classList.remove('grabbing');
  }
  els.trackMap.addEventListener('pointerup', endTrackDrag);
  els.trackMap.addEventListener('pointercancel', endTrackDrag);

  // ---------------------------------------------------------------- nav
  SIMS.forEach(function (s) {
    var b = document.createElement('button');
    b.type = 'button';
    b.className = 'tab';
    b.innerHTML = '<i style="background:' + s.accent + '"></i>' + s.label;
    b.onclick = function () { UI.userPicked = Date.now(); setView(s.id === 'ac' ? 'ac-drive' : 'ets2-drive'); };
    s.node = b;
    els.tabs.appendChild(b);
  });

  VIEWS.forEach(function (v) {
    var b = document.createElement('button');
    b.type = 'button';
    b.className = 'subtab';
    b.textContent = v.label;
    b.onclick = function () { UI.userPicked = Date.now(); setView(v.id); };
    v.node = b;
    if (v.id === v.sim + '-box') {
      var group = boxGroupFor(v.sim);
      group.appendChild(b);
      if (!group.parentNode) els.subtabs.appendChild(group);
    } else {
      els.subtabs.appendChild(b);
    }
  });
  updateBoxGroupState('ac');
  updateBoxGroupState('ets2');

  els.status.onclick = function () {
    if (UI.connState === 'live') return;
    retry = CFG.reconnectMin;
    try { if (sock) { manualClose = true; sock.close(); } } catch (e) {}
    connect();
  };

  function setView(id, fromSource) {
    var v = VIEWS.filter(function (x) { return x.id === id; })[0];
    if (!v) return;
    UI.view = id;
    UI.sim = v.sim;
    UI.profile = v;
    var sim = SIMS.filter(function (s) { return s.id === v.sim; })[0];

    els.shell.setAttribute('data-mode', id);
    els.shell.setAttribute('data-sim', v.sim);
    els.shell.style.setProperty('--ac', v.accent);
    // Buton kutusu sayfalarinda (ac-box/ets2-box ve kullanici sayfalari) glow
    // istenmiyor - --ac-dim yalnizca box-shadow/text-shadow glow icin
    // kullanildigindan (bkz. style.css), burada transparent yapmak rengi
    // degistirmeden glow'u kapatir.
    var isBoxView = id === 'ac-box' || id === 'ets2-box' || !!v.isPage;
    els.shell.style.setProperty('--ac-dim', isBoxView ? 'transparent' : 'color-mix(in oklab, ' + v.accent + ' 45%, transparent)');
    setText('simLabel', sim.label);

    SIMS.forEach(function (s) {
      var on = s.id === v.sim;
      s.node.classList.toggle('active', on);
      s.node.style.borderColor = on ? sim.accent : '';
      s.node.style.background = on ? 'color-mix(in oklab, ' + sim.accent + ' 16%, transparent)' : '';
      s.node.style.boxShadow = on ? '0 0 26px color-mix(in oklab, ' + sim.accent + ' 32%, transparent), inset 0 0 20px color-mix(in oklab, ' + sim.accent + ' 12%, transparent)' : '';
    });
    VIEWS.forEach(function (x) {
      x.node.hidden = x.sim !== v.sim;
      x.node.classList.toggle('active', x.id === id);
    });
    for (var k in panels) panels[k].classList.toggle('active', k === id);

    if (!UI.live) {
      T.maxRpm = v.maxRpm; T.redline = v.redline;
      T.speed = Math.min(T.speed, v.maxSpeed);
      T.rpm = rpmFromSpeed(T.gearRaw, T.speed);
    }

    for (var g in gauges) gauges[g].last = {};
    for (var s2 in shifters) shifters[s2].last = null;
    for (var i = 0; i < leds.length; i++) leds[i].on = null;
    if (fromSource) UI.userPicked = 0;
  }

  function rpmFromSpeed(gearRaw, speed) {
    var p = UI.profile, lbl = gearLabel(gearRaw);
    if (lbl === 'N') return p.idle + Math.min(1, speed / p.maxSpeed) * 300;
    var ratio = p.ratios[lbl] || p.ratios['6'];
    return clamp(p.idle + speed * ratio, p.idle, T.maxRpm);
  }

  // ---------------------------------------------------------------- manual sim
  function manualStep(dt) {
    if (!UI.manualAuto) return;
    var p = UI.profile;
    if (T.gearRaw < 1) T.gearRaw = 1;
    UI.manualT += dt;
    var phase = (UI.manualT % 26) / 26;
    var target = phase < 0.62 ? p.maxSpeed * 0.8 : p.maxSpeed * 0.04;
    T.speed += (target - T.speed) * dt * (phase < 0.62 ? 0.55 : 1.2);
    var rpm = rpmFromSpeed(T.gearRaw, T.speed);
    var gi = GEARS.indexOf(gearLabel(T.gearRaw));
    if (rpm > T.redline * 0.98 && gi < 7) T.gearRaw = Math.max(1, T.gearRaw + 1);
    else if (rpm < p.idle + (T.redline - p.idle) * 0.22 && T.gearRaw > 1) T.gearRaw--;
    if (T.speed < 2 && T.gearRaw !== 1) T.gearRaw = 1;
    T.rpm = rpmFromSpeed(T.gearRaw, T.speed);
    T.throttle = phase < 0.62 ? 0.92 : 0.02;
    T.brake = phase < 0.62 ? 0 : 0.4;
    T.clutch = 0;
    T.steer = Math.sin(UI.manualT * 0.7) * (UI.view === 'ac-drift' ? 90 : 25);
    T.slip = UI.view === 'ac-drift' ? 24 * Math.sin(UI.manualT * 1.15) + 9 * Math.sin(UI.manualT * 2.7) : T.slip * 0.9;
    T.drifting = Math.abs(T.slip) > 15 && T.speed > 20;
    T.driftMs = T.drifting ? (T.driftMs + dt * 1000) : 0;
    if (!T.drifting && !T.last && Math.abs(T.slip) < 4 && UI.manualT > 6) {
      T.last = { maxAngleDeg: 38.4, avgAngleDeg: 22.1, maxSpeedKmh: 128, maxLateralG: 1.24, durationMs: 7400, distanceMeters: 214 };
    }
    T.latG = Math.sin(UI.manualT * 1.1) * 1.2;
    T.lonG = (phase < 0.62 ? 0.8 : -0.9) + Math.sin(UI.manualT * 3) * 0.1;
    T.worldX += Math.sin(UI.manualT * 0.25) * T.speed * dt * 0.28;
    T.worldZ += Math.cos(UI.manualT * 0.25) * T.speed * dt * 0.28;
    T.heading = (UI.manualT * 12) % 360;
    T.perf = { isRunning: phase < 0.62, ms0To100: 4820, ms100To200: 9140, ms0To200: 13960, msQuarterMile: 12640, distanceMeters: T.speed * 8 };
    T.handbrake = T.speed < 2 ? 1 : 0;
  }

  // ---------------------------------------------------------------- render
  var lastFrame = performance.now(), clockAt = 0;

  function frame(now) {
    var dt = Math.min(0.05, (now - lastFrame) / 1000);
    lastFrame = now;
    if (UI.live && UI.packetAt && now - UI.packetAt > CFG.staleMs) {
      // Sadece UI'yi "Offline" yapmak yetmez: soket yari-acik kalmis olabilir
      // (ornegin ag adaptoru kisa sureligine uyudugunda gercek bir "close"
      // event'i hic gelmeyebilir). Soketi kendimiz kapatip hemen yeniden
      // baglanarak gercek bir TCP/WS handshake zorluyoruz.
      setConn('offline');
      retry = CFG.reconnectMin;
      try { if (sock) { manualClose = true; sock.close(); } } catch (e) {}
      connect();
    }
    if (!UI.live) manualStep(dt);

    R.speed = approach(R.speed, T.speed, 14, dt);
    R.rpm = approach(R.rpm, T.rpm, 18, dt);
    R.slip = approach(R.slip, T.slip, 22, dt);
    R.throttle = approach(R.throttle, T.throttle, 20, dt);
    R.brake = approach(R.brake, T.brake, 20, dt);
    R.clutch = approach(R.clutch, T.clutch, 20, dt);
    R.handbrake = approach(R.handbrake, T.handbrake, 20, dt);
    R.steer = approach(R.steer, T.steer, 16, dt);

    drawCommon(now);
    if (UI.view === 'ac-drive') drawDrive();
    else if (UI.view === 'ac-drift') drawDrift(now);
    else if (UI.view === 'ets2-drive') drawEts2(now);

    requestAnimationFrame(frame);
  }

  function drawCommon(now) {
    var start = T.redline * 0.62, span = Math.max(200, T.redline - start);
    els.leds.classList.toggle('over', R.rpm > T.redline);
    var ac = els.shell.style.getPropertyValue('--ac').trim() || '#3f9dff';
    for (var i = 0; i < 8; i++) {
      var on = R.rpm >= start + span * ((i + 1) / 8);
      if (leds[i].on !== on) {
        var col = i < 4 ? ac : (i < 6 ? '#f5d020' : '#ff3b4e');
        leds[i].n.style.background = on ? col : 'rgba(255,255,255,.07)';
        leds[i].n.style.boxShadow = on ? '0 0 14px ' + col : 'none';
        leds[i].on = on;
      }
    }

    var lbl = gearLabel(T.gearRaw);
    var gs = gauges[UI.view + '-spd'], gr = gauges[UI.view + '-rpm'];
    if (gs) drawDial(gs, R.speed, lbl);
    if (gr) drawDial(gr, R.rpm);
    var sh = shifters[UI.view];
    if (sh) drawShifter(sh, lbl);

    setText('gateLabel', lbl === 'N' ? 'Neutral' : lbl === 'R' ? 'Reverse' : 'Gate ' + lbl);
    setText('speedKmh', Math.round(R.speed) + ' km/h');
    setText('vehicleName', T.vehicle || (UI.live ? '—' : 'Manual mode'));

    setText('throttlePct', Math.round(R.throttle * 100) + '%');
    setWidth('throttlePct', R.throttle * 100);
    setText('brakePct', Math.round(R.brake * 100) + '%');
    setWidth('brakePct', R.brake * 100);
    setText('clutchPct', Math.round(R.clutch * 100) + '%');
    setWidth('clutchPct', R.clutch * 100);
    drawPedals(now);
    setText('latG', T.latG.toFixed(2));
    setText('lonG', T.lonG.toFixed(2));

    drawMedia(now);

    if (now - clockAt > 1000) {
      clockAt = now;
      var d = new Date();
      setText('clock', ('0' + d.getHours()).slice(-2) + ':' + ('0' + d.getMinutes()).slice(-2));
      if (UI.live && UI.hz) els.statusRate.textContent = Math.round(UI.hz) + ' Hz';
    }
  }

  function drawMedia(now) {
    if (!media.hasSession && UI.live) {
      setText('trackTitle', 'No media session');
      setText('trackArtist', '—'); setText('mediaApp', '—');
      setText('trackPos', '0:00'); setText('trackDur', '0:00'); setWidth('trackPct', 0);
      setArt('mediaArt', '');
      return;
    }
    var title = media.title || (UI.live ? 'No media session' : 'Night Corridor');
    var artist = media.artist || (UI.live ? '—' : 'Kavinsky · Outrun');
    var dur = media.durMs || (UI.live ? 0 : 242000);
    var pos = media.posMs + (media.isPlaying ? (now - media.at) : 0);
    if (!media.hasSession && !UI.live) pos = (now % 242000);
    pos = dur ? clamp(pos, 0, dur) : 0;
    setText('trackTitle', title);
    setText('trackArtist', artist);
    setText('mediaApp', media.app || '—');
    setText('trackPos', mmss(pos));
    setText('trackDur', mmss(dur));
    setWidth('trackPct', dur ? pos / dur * 100 : 0);
    setArt('mediaArt', media.art);
  }

  function perfPill(node) {
    if (!node) return;
    var p = T.perf;
    var state = p && p.isRunning ? 'RUNNING'
      : (T.speed < 1 && T.throttle >= 0.95) ? 'ARMED' : 'IDLE';
    if (node.textContent !== state) { node.textContent = state; node.setAttribute('data-state', state.toLowerCase()); }
    setText('ms0to100', p ? fmtMs(p.ms0To100) : '—');
    setText('ms100to200', p ? fmtMs(p.ms100To200) : '—');
    setText('ms0to200', p ? fmtMs(p.ms0To200) : '—');
    setText('msQuarter', p ? fmtMs(p.msQuarterMile) : '—');
    setText('runDistance', p ? fmtM(p.distanceMeters) : '—');
    setWidth('runPct', p ? clamp(p.distanceMeters / 402.336 * 100, 0, 100) : 0);
  }

  function drawDrive() {
    perfPill(els.perfPill);
    setText('steerDeg', (R.steer >= 0 ? '' : '') + R.steer.toFixed(0) + '°');
    els.steerDrive.style.transform = 'translateX(' + clamp(R.steer / 180, -0.5, 0.5) * 100 + '%)';
    setText('locationName', T.location || '—');
    drawCarStatus();

    if (trackMap && GOT.world) {
      // normX/normY, canli T.worldX/worldZ'nin trackMap'in (mapRoute noktalarindan
      // turetilmis) sinir kutusu icindeki oranidir - backend'de artik hicbir
      // olcekleme/kalibrasyon YAPILMAZ (bkz. applyMapRoute/boundsFromPoints).
      var rect = mapPathRect();
      var normX = clamp((T.worldX - trackMap.minX) / trackMap.spanX, 0, 1);
      var normY = clamp((T.worldZ - trackMap.minZ) / trackMap.spanZ, 0, 1);
      carLocal = {
        x: rect.x0 + normX * rect.w,
        y: rect.y0 + normY * rect.h
      };
      if (tzoom.follow) followTick();
      var scr = localToScreen(carLocal.x, carLocal.y);
      // following: map itself carries the -heading rotation, so the marker stays
      // upright; not following: map is static, so the marker rotates to true heading
      var markerDeg = T.heading + MAP_HEADING_OFFSET + tzoom.theta;
      var markerScale = 1 + (tzoom.k - 1) * 0.3;
      // Salt gorsel: ikonu pist cizgisinin TAM ustune degil, yanina koyar -
      // konum verisini (carLocal) ETKILEMEZ, sadece trackDot'un ekran piksel
      // konumuna eklenir. tzoom.k ile CARPILIR ki sabit bir ekran-pikseli olarak
      // KALMASIN - yakinlastirinca pist/cizgi ekranda buyudukce bu bosluk da
      // ORANTILI buyusun (aksi halde sabit degerde yakinlastirinca cizginin yaninda
      // gorece kuculup ikon tekrar cizgiye "yapismis" gibi gorunuyordu).
      els.trackDot.style.left = (scr.x + 0 * tzoom.k).toFixed(1) + 'px';
      els.trackDot.style.top = scr.y.toFixed(1) + 'px';
      els.trackDot.style.transform = 'translate(-50%,-50%) rotate(' + markerDeg.toFixed(1) + 'deg) scale(' + markerScale.toFixed(2) + ')';
      els.trackDot.style.opacity = '1';
    } else {
      carLocal = null;
      stopFollow();
      els.trackDot.style.opacity = '0';
    }
  }

  function drawDrift(now) {
    var a = R.slip, abs = Math.min(45, Math.abs(a)), half = abs / 45 * 50;
    els.slipFill.setAttribute('stroke-dasharray', half.toFixed(1) + ' 100');
    els.slipFill.setAttribute('stroke-dashoffset', a < 0 ? (-(50 - half)).toFixed(1) : '-50');
    els.slipCar.setAttribute('transform', 'translate(230 116) rotate(' + a.toFixed(1) + ')');
    setText('angleAbs', Math.round(abs) + '°');
    setText('angleSide', 'DEGREES ' + (a < -0.5 ? 'LEFT' : a > 0.5 ? 'RIGHT' : 'CENTRE'));
    setText('driftBadge', T.drifting ? 'DRIFTING' : abs > 6 ? 'TRANSITION' : 'STRAIGHT');

    var st = T.drifting ? 'DRIFTING' : 'IDLE';
    if (els.driftPill.textContent !== st) {
      els.driftPill.textContent = st;
      els.driftPill.setAttribute('data-state', T.drifting ? 'running' : 'idle');
    }
    els.liveSession.classList.toggle('active', T.drifting);
    setText('driftDuration', T.drifting ? fmtSec(T.driftMs) : '0.0 s');

    var L = T.last;
    setText('lastScore', L ? (Math.round(L.avgAngleDeg * (L.durationMs / 1000) * 10 * 10) / 10).toFixed(1) : '—');
    setText('lastMaxAngle', L ? L.maxAngleDeg.toFixed(1) + '°' : '—');
    setText('lastAvgAngle', L ? L.avgAngleDeg.toFixed(1) + '°' : '—');
    setText('lastMaxSpeed', L ? Math.round(L.maxSpeedKmh) + ' km/h' : '—');
    setText('lastMaxG', L ? L.maxLateralG.toFixed(2) : '—');
    setText('lastDuration', L ? fmtSec(L.durationMs) : '—');
    setText('lastDistance', L ? fmtM(L.distanceMeters) : '—');

    if (now - UI.traceAt > 1000 / CFG.traceHz) {
      UI.traceAt = now;
      var buf = UI.trace, n = buf.length;
      buf.copyWithin(0, 1);
      buf[n - 1] = a;
      if (UI.traceLen < n) UI.traceLen++;
      var pts = '', s0 = n - UI.traceLen;
      for (var i = s0; i < n; i++) {
        pts += ((i - s0) / Math.max(1, UI.traceLen - 1) * 560).toFixed(1) + ',' +
               (34 - clamp(buf[i], -45, 45) / 45 * 30).toFixed(1) + ' ';
      }
      els.trace.setAttribute('points', pts);
    }
  }

  // ---------------------------------------------------------------- ETS2 real world map
  // Tiles come straight from Unicor-p/SCS_Map_Tiles (an actively-maintained open
  // community project that renders these directly from the game's own map data),
  // hosted on GitHub - no local generation/tooling needed, works for every user.
  // Calibration below is that project's own TileMapInfo.json: map X maps directly
  // to image X; map "y1/y2" is really the game's Z axis (Y is elevation/up in
  // ETS2's 3D coordinates, not the top-down map's vertical axis).
  var ETS2_MAP = {
    x1: -94621.8047, x2: 79370.13,
    y1: -80209.1641, y2: 93782.77,
    tileSize: 512, minZoom: 0, maxZoom: 8,
    tilesBaseUrl: 'https://raw.githubusercontent.com/Unicor-p/SCS_Map_Tiles/master/ets2/latest/Tiles'
  };
  var ets2Map = ETS2_MAP;
  var ets2View = { z: 6, cx: 0, cz: 0, follow: true };
  var ets2Tiles = {}; // "z/x/y" -> Image (loading or loaded, cached for the session)
  var ets2Drag = { active: false, px: 0, py: 0 };
  // Kucuk gorsel kalibrasyon duzeltmesi - kamyon ikonu haritadaki yola gore
  // olmasi gerekenden hafif sola bakiyordu, kullanici 7 derece saga cevirdi.
  var ETS2_MARKER_HEADING_OFFSET = 7;

  els.ets2Map.classList.add('has-realmap');
  els.ets2MapControls.hidden = false;
  els.ets2MapNote.textContent = 'Drag to pan · scroll to zoom';
  els.ets2Center.classList.add('active');

  function ets2Scale(z) { return (ets2Map.tileSize * Math.pow(2, z)) / (ets2Map.x2 - ets2Map.x1); }

  function ets2TileImage(z, x, y) {
    var key = z + '/' + x + '/' + y;
    var img = ets2Tiles[key];
    if (!img) {
      img = new Image();
      img.src = ets2Map.tilesBaseUrl + '/' + key + '.png';
      ets2Tiles[key] = img;
    }
    return img;
  }

  function drawEts2RealMap(now) {
    var canvas = els.ets2MapCanvas;
    var w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    if (canvas.width !== w) canvas.width = w;
    if (canvas.height !== h) canvas.height = h;
    var ctx = canvas.getContext('2d');

    if (ets2View.follow) { ets2View.cx = T.worldX; ets2View.cz = T.worldZ; }

    var z = ets2View.z, scale = ets2Scale(z), totalTiles = Math.pow(2, z), ts = ets2Map.tileSize;
    // Heading-up: the truck's direction of travel always points to screen-up:
    // the WORLD rotates under a screen-centered pivot instead of a fixed north-up
    // map with a rotating car icon.
    var rot = (T.heading + ETS2_MARKER_HEADING_OFFSET) * Math.PI / 180;
    var viewAbsX = (ets2View.cx - ets2Map.x1) * scale;
    var viewAbsY = (ets2View.cz - ets2Map.y1) * scale;

    ctx.fillStyle = '#0a0c14';
    ctx.fillRect(0, 0, w, h);

    ctx.save();
    ctx.translate(w / 2, h / 2);
    ctx.rotate(rot);
    ctx.translate(-viewAbsX, -viewAbsY);

    // Rotation means the visible screen rectangle maps to a diamond in absolute-
    // pixel space, not an axis-aligned one - over-fetch a circle around the view
    // center (radius = half the screen diagonal + one tile) rather than doing
    // exact rotated-rect/tile intersection math.
    var radius = Math.sqrt(w * w + h * h) / 2 + ts;
    var tx0 = Math.max(0, Math.floor((viewAbsX - radius) / ts));
    var tx1 = Math.min(totalTiles - 1, Math.floor((viewAbsX + radius) / ts));
    var ty0 = Math.max(0, Math.floor((viewAbsY - radius) / ts));
    var ty1 = Math.min(totalTiles - 1, Math.floor((viewAbsY + radius) / ts));
    for (var ty = ty0; ty <= ty1; ty++) {
      for (var tx = tx0; tx <= tx1; tx++) {
        var img = ets2TileImage(z, tx, ty);
        if (img.complete && img.naturalWidth) {
          ctx.drawImage(img, tx * ts, ty * ts, ts, ts);
        }
      }
    }

    if (now - UI.trailAt > 200) {
      UI.trailAt = now;
      UI.trail.push(T.worldX, T.worldZ);
      if (UI.trail.length > 600) UI.trail.splice(0, 2);
    }
    if (UI.trail.length > 2) {
      ctx.beginPath();
      for (var i = 0; i < UI.trail.length; i += 2) {
        var px = (UI.trail[i] - ets2Map.x1) * scale;
        var py = (UI.trail[i + 1] - ets2Map.y1) * scale;
        if (i === 0) ctx.moveTo(px, py); else ctx.lineTo(px, py);
      }
      ctx.strokeStyle = els.shell.style.getPropertyValue('--ac').trim() || '#3f9dff';
      ctx.lineWidth = 3;
      ctx.lineCap = 'round';
      ctx.lineJoin = 'round';
      ctx.globalAlpha = .8;
      ctx.stroke();
      ctx.globalAlpha = 1;
    }

    // Truck marker: positioned like everything else (follows pan), but its OWN
    // rotation cancels the world rotation out - it always points straight up.
    var carAbsX = (T.worldX - ets2Map.x1) * scale;
    var carAbsY = (T.worldZ - ets2Map.y1) * scale;
    ctx.save();
    ctx.translate(carAbsX, carAbsY);
    ctx.rotate(-rot);
    ctx.beginPath();
    ctx.moveTo(0, -15); ctx.lineTo(10, 13); ctx.lineTo(0, 7); ctx.lineTo(-10, 13); ctx.closePath();
    ctx.fillStyle = '#f4f4f7';
    ctx.fill();
    ctx.restore();

    ctx.restore();
  }

  els.ets2MapCanvas.addEventListener('wheel', function (e) {
    if (!ets2Map) return;
    e.preventDefault();
    ets2View.z = clamp(ets2View.z + (e.deltaY < 0 ? 1 : -1), ets2Map.minZoom, ets2Map.maxZoom);
  }, { passive: false });
  els.ets2MapCanvas.addEventListener('pointerdown', function (e) {
    if (!ets2Map) return;
    ets2Drag.active = true;
    ets2Drag.px = e.clientX; ets2Drag.py = e.clientY;
    ets2View.follow = false;
    els.ets2Center.classList.remove('active');
    els.ets2MapCanvas.setPointerCapture(e.pointerId);
    els.ets2MapCanvas.classList.add('grabbing');
  });
  els.ets2MapCanvas.addEventListener('pointermove', function (e) {
    if (!ets2Drag.active) return;
    var dx = e.clientX - ets2Drag.px, dy = e.clientY - ets2Drag.py;
    ets2Drag.px = e.clientX; ets2Drag.py = e.clientY;
    var scale = ets2Scale(ets2View.z);
    // Screen drag delta -> world delta: the map is rotated (heading-up), so a
    // screen-right drag isn't necessarily a world+X move - rotate the delta
    // back by the CURRENT heading before converting px -> world units.
    var rot = (T.heading + ETS2_MARKER_HEADING_OFFSET) * Math.PI / 180;
    var cos = Math.cos(rot), sin = Math.sin(rot);
    var worldDx = dx * cos + dy * sin;
    var worldDy = -dx * sin + dy * cos;
    ets2View.cx -= worldDx / scale;
    ets2View.cz -= worldDy / scale;
  });
  function ets2EndDrag() { ets2Drag.active = false; els.ets2MapCanvas.classList.remove('grabbing'); }
  els.ets2MapCanvas.addEventListener('pointerup', ets2EndDrag);
  els.ets2MapCanvas.addEventListener('pointercancel', ets2EndDrag);
  els.ets2ZoomIn.onclick = function () { if (ets2Map) ets2View.z = clamp(ets2View.z + 1, ets2Map.minZoom, ets2Map.maxZoom); };
  els.ets2ZoomOut.onclick = function () { if (ets2Map) ets2View.z = clamp(ets2View.z - 1, ets2Map.minZoom, ets2Map.maxZoom); };
  els.ets2Center.onclick = function () {
    if (!ets2Map) return;
    ets2View.follow = true;
    ets2View.cx = T.worldX; ets2View.cz = T.worldZ;
    els.ets2Center.classList.add('active');
  };

  function drawEts2(now) {
    perfPill(els.perfPillEts2);
    drawEts2Status();
    setText('locationName', T.location || '—');
    setText('heading', Math.round(T.heading) + '°');
    setText('worldX', Math.round(T.worldX) + ' m');
    setText('worldZ', Math.round(T.worldZ) + ' m');

    if (ets2Map) {
      drawEts2RealMap(now);
      return;
    }

    if (now - UI.trailAt > 200) {
      UI.trailAt = now;
      UI.trail.push(T.worldX, T.worldZ);
      if (UI.trail.length > 600) UI.trail.splice(0, 2);
    }
    var span = 900, cx = T.worldX, cz = T.worldZ, pts = '';
    for (var i = 0; i < UI.trail.length; i += 2) {
      var x = 310 + (UI.trail[i] - cx) / span * 620;
      var y = 202 + (UI.trail[i + 1] - cz) / span * 404;
      pts += x.toFixed(1) + ',' + y.toFixed(1) + ' ';
    }
    els.mapTrail.setAttribute('points', pts);
    els.mapCar.setAttribute('transform', 'translate(310 202) rotate(' + T.heading.toFixed(1) + ')');
  }

  // ---------------------------------------------------------------- boot
  setView('ac-drive');
  UI.manualAuto = true;
  setConn('connecting');
  connect();
  requestAnimationFrame(frame);
  window.addEventListener('beforeunload', function () { manualClose = true; if (sock) try { sock.close(); } catch (e) {} });

  window.SynxDashboard = { push: applyTelemetry, media: applyMedia, mapRoute: applyMapRoute, trackMap: applyTrackMap, state: T, setView: setView };
})();
