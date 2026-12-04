<!--
================================================================================
  组件：TabResult.vue
  所属：配置面板 - 抽取结果设置 Tab
  路由：由 ConfigPanel.vue 直接引用，不是独立路由页面

================================================================================
  一、功能概述
================================================================================
  配置抽取结果浮窗的外观与音效。包含三张卡片：

    卡片         | 功能
    ─────────────┼──────────────────────────────────────────
    浮窗外观     | 背景/边框颜色、透明度、装饰角色显示开关
    结果暂留浮窗 | 抽取结束后在屏幕右上角保留本次结果，可手动关闭
    音效控制     | 抽取音效开关与音量；背景音乐上传（customs）与开关/音量/起始位置/淡入淡出

  数据流：父组件 ConfigPanel 通过 :pickResultDialog 传入配置对象，
          本组件通过 $emit('update:pickResultDialog', ...) 上报修改。

================================================================================
  二、Props / Emits
================================================================================
  pickResultDialog  — 抽取结果配置对象（来自父组件 draft.pickResultDialog）
  emit('update:pickResultDialog') — 通知父组件更新配置

  注意：必须传递完整新对象（展开原对象 + 覆盖修改字段），
        不可直接修改 props 的属性。

================================================================================
  三、依赖
================================================================================
  riz-ui 组件：rizui_card, rizui_cfgrow, rizui_switch, rizui_slider, rizui_timeline, rizui_colorpicker, rizui_text, rizui_button
  Vue API：computed, ref, watch, onMounted, onBeforeUnmount

================================================================================
  四、背景音乐（BGM）存储方案
================================================================================
  背景音乐为版权资源，不随仓库分发，默认无背景音乐，由用户自行上传：
    - 上传校验：扩展名白名单 + HTMLAudioElement 可解码性 + 时长解析（probeAudio）
    - 存储：customs/custom_<时间戳>.yml（purpose=bgm，含 duration 时长字段）
    - 配置：pickResultDialog.bgmCustomId 只存引用，不内嵌音频数据
    - 时间轴：max 跟随音乐实际时长（bgmDuration），起始位置超限自动回退 0
    - 未上传 BGM 时：播放开关/音量/起始位置/淡入淡出全部禁用，并提示先上传
    - 播放：DCompResultWindow 从 ConfigCache 读取 custom id，经 CustomsStore 解析为音频数据

================================================================================
  五、更新记录
================================================================================
  2026-08-29
    - 背景音乐改为 customs/ 可加载资源（默认无），支持上传/移除、格式与
      可解码性校验、时间轴同步音乐时长、未上传时调整项禁用
    - 移除仓库内 public/sound/bgm.mp3（版权音乐）
    - 上传改为内存暂存：BGM 先暂存主进程内存（不落盘），“应用”时才写入 customs/；
      移除/换歌的旧资源在应用时由主进程统一删除
    - 抽取音效改为 customs/ 可加载资源（默认无）；音效卡片新增 上传/试听/移除，
      与 BGM 同一 staged 暂存机制；未上传时开关与音量禁用
    - 打包后 Arona 装饰图失效：src="/image/..." 绝对路径在 file:// 下解析失败，
      改用 resolveAssetUrl 按协议拼接

  最后更新：2026-08-29
================================================================================
-->
<template>
  <div class="tab-page">
    <!--
      一、浮窗外观
      控制抽取结果浮窗的视觉呈现
    -->
    <rizui_card title="浮窗外观" desc="调整抽取结果浮窗的视觉样式" icon="fa-solid fa-eye">
      <!-- 背景色 -->
      <rizui_cfgrow label="浮窗背景颜色" hint="结果浮窗的整体底色">
        <rizui_colorpicker v-model="pickResultDialog.panelBgColor" :color="tabTheme" teleport=".config-left" />
      </rizui_cfgrow>
      <!-- 边框色 -->
      <rizui_cfgrow label="浮窗边框颜色" hint="结果浮窗的外框描边颜色">
        <rizui_colorpicker v-model="pickResultDialog.panelBorderColor" :color="tabTheme" teleport=".config-left" />
      </rizui_cfgrow>
      <!-- 透明度滑块：内部存储 0-1，UI 显示 10-100% -->
      <rizui_cfgrow label="浮窗不透明度" hint="数值越高越不透明，100% 为完全不透明">
        <rizui_slider :model-value="opacityPercent" :min="10" :max="100" :color="tabTheme" display="%" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,panelOpacity:$event/100})" />
      </rizui_cfgrow>
      <rizui_infobox 
        type="error"
        text="由于性能优化，我们已移除了普拉娜&阿罗娜两小只"
      />
    </rizui_card>

    <!--
      二、结果暂留浮窗
      抽取结束后在屏幕右上角保留本次结果
    -->
    <rizui_card title="结果暂留浮窗" desc="抽取结束后在屏幕右上角保留本次结果" icon="fa-solid fa-thumbtack">
      <rizui_cfgrow label="启用结果暂留浮窗" hint="开启后，抽取结束会在屏幕右上角显示本次抽取结果；点按浮窗上的 ✕ 可暂时关闭">
        <rizui_switch
          :model-value="pickResultDialog.showLastResult === true"
          :color="tabTheme"
          @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,showLastResult:$event})"
        />
      </rizui_cfgrow>
      <rizui_cfgrow label="浮窗背景颜色" hint="结果暂留浮窗的整体底色" :disabled="!pickResultDialog.showLastResult">
        <rizui_colorpicker v-model="pickResultDialog.lastResultBgColor" :color="tabTheme" teleport=".config-left" />
      </rizui_cfgrow>
      <rizui_cfgrow label="浮窗边框颜色" hint="结果暂留浮窗的外框描边颜色" :disabled="!pickResultDialog.showLastResult">
        <rizui_colorpicker v-model="pickResultDialog.lastResultBorderColor" :color="tabTheme" teleport=".config-left" />
      </rizui_cfgrow>
      <rizui_cfgrow label="浮窗不透明度" hint="数值越高越不透明，100% 为完全不透明" :disabled="!pickResultDialog.showLastResult">
        <rizui_slider
          :model-value="lastResultOpacityPercent"
          :min="10" :max="100"
          :color="tabTheme" display="%"
          @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,lastResultOpacity:$event/100})"
        />
      </rizui_cfgrow>
      <rizui_cfgrow label="自动关闭时长" hint="0 表示不自动关闭；大于 0 时浮窗底部显示随时间收缩的进度条" :disabled="!pickResultDialog.showLastResult">
        <rizui_slider
          :model-value="pickResultDialog.lastResultAutoCloseSeconds ?? 0"
          :min="0" :max="100" :step="1"
          :color="tabTheme"
          :display-value="autoCloseDisplay"
          @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,lastResultAutoCloseSeconds:$event})"
        />
      </rizui_cfgrow>
  </rizui_card>

    <!--
      三、音效控制
      抽取音效 / BGM 的开关、音量、时间参数
    -->
    <rizui_card title="音效控制" desc="抽取时的音频反馈设置" icon="fa-solid fa-music">
      <!-- 抽取音效资源：上传 / 移除 / 试听（存于 customs/ 目录，默认无音效） -->
      <rizui_cfgrow label="抽取音效" :hint="gachaHint" stack>
        <div class="bgm-picker-row">
          <rizui_text :model-value="gachaDisplay" readonly :placeholder="gachaPlaceholder" :color="tabTheme" style="flex: 1; min-width: 0; text-align: left;" />
          <rizui_button :text="gachaUploading ? '上传中…' : '上传'" l-icon="fa-solid fa-upload" primary :color="tabTheme" @click="gachaFileInput?.click()" :disabled="gachaUploading" />
          <rizui_button :text="gachaPreviewPlaying ? '停止' : '试听'" l-icon="fa-solid fa-play" :color="tabTheme" @click="previewGachaSound" :disabled="!hasGachaSound" />
          <rizui_button text="移除" l-icon="fa-solid fa-trash" danger @click="removeGachaSound" :disabled="!hasGachaSound" />
          <input ref="gachaFileInput" type="file" accept="audio/*" @change="handleGachaPick" style="display:none" />
        </div>
        <rizui_infobox text="支持 mp3 / wav / ogg / flac / m4a / aac（opus 与 webm 暂不支持）,音频将以 Base64 存储到配置文件中" style="margin-top: 20px;"/>
      </rizui_cfgrow>

      <!-- 抽取音效开关（未上传时禁用） -->
      <rizui_cfgrow label="播放抽取音效" :hint="playGachaHint" :disabled="!hasGachaSound">
        <rizui_switch :model-value="hasGachaSound && pickResultDialog.defaultPlayGachaSound" :color="tabTheme" :disabled="!hasGachaSound" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,defaultPlayGachaSound:$event})" />
      </rizui_cfgrow>
      <!-- 音效音量 -->
      <rizui_cfgrow label="抽取音效音量" hint="提示音的响度百分比" :disabled="!hasGachaSound">
        <rizui_slider :model-value="pickResultDialog.soundVolume ?? 80" :min="0" :max="100" :color="tabTheme" display="%" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,soundVolume:$event})" />
      </rizui_cfgrow>
      <!-- BGM 资源：上传 / 移除（存于 customs/ 目录，默认无背景音乐） -->
      <rizui_cfgrow label="背景音乐" :hint="bgmHint" stack>
        <div class="bgm-picker-row">
          <rizui_text :model-value="bgmDisplay" readonly :placeholder="bgmPlaceholder" :color="tabTheme" style="flex: 1; min-width: 0; text-align: left;" />
          <rizui_button :text="bgmUploading ? '上传中…' : '上传'" l-icon="fa-solid fa-upload" primary :color="tabTheme" @click="bgmFileInput?.click()" :disabled="bgmUploading" />
          <rizui_button text="移除" l-icon="fa-solid fa-trash" danger @click="removeBgm" :disabled="!hasBgm" />
          <input ref="bgmFileInput" type="file" accept="audio/*" @change="handleBgmPick" style="display:none" />
        </div>
          <rizui_infobox text="支持 mp3 / wav / ogg / flac / m4a / aac（opus 与 webm 暂不支持）,音频将以 Base64 存储到配置文件中" style="margin-top: 20px;"/>
      </rizui_cfgrow>

      <!-- BGM 开关（未上传时禁用） -->
      <rizui_cfgrow label="播放抽取音乐" :hint="playMusicHint" :disabled="!hasBgm">
        <rizui_switch :model-value="hasBgm && pickResultDialog.playMusic" :color="tabTheme" :disabled="!hasBgm" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,playMusic:$event})" />
      </rizui_cfgrow>
      <!-- BGM 音量 -->
      <rizui_cfgrow label="抽取音乐音量" hint="背景音乐的响度百分比" :disabled="!hasBgm">
        <rizui_slider :model-value="pickResultDialog.musicVolume ?? 60" :min="0" :max="100" :color="tabTheme" display="%" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,musicVolume:$event})" />
      </rizui_cfgrow>
      <!-- BGM 起始秒数，时间轴 max 跟随音乐时长 -->
      <rizui_cfgrow label="播放起始位置" :hint="'BGM 从指定秒数开始播放（' + formatTime(bgmStartClamped) + ' / ' + formatTime(bgmDuration) + '）'" stack :disabled="!hasBgm">
        <rizui_timeline :model-value="bgmStartClamped" :min="0" :max="bgmMaxTime" :color="tabTheme" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,bgmStartTime:$event})" />
        <div style="margin-top: 6px;">
          <button class="preview-btn" @click="previewBgm" :style="{ color: tabTheme, borderColor: tabTheme }" :disabled="!hasBgm">
            <i class="fa-solid" :class="previewPlaying ? 'fa-stop' : 'fa-play'"></i>
            {{ previewPlaying ? '停止' : '试听' }}
          </button>
        </div>
      </rizui_cfgrow>
      <!-- BGM 淡入淡出渐变秒数 -->
      <rizui_cfgrow label="淡入淡出时长" hint="BGM 开始和结束时的渐变过渡秒数" :disabled="!hasBgm">
        <rizui_slider :model-value="pickResultDialog.bgmFadeDuration ?? 1.5" :min="0.5" :max="5" :step="0.1" :color="tabTheme" :display-value="(pickResultDialog.bgmFadeDuration ?? 1.5).toFixed(1) + 's'" @update:model-value="$emit('update:pickResultDialog',{...pickResultDialog,bgmFadeDuration:$event})" />
      </rizui_cfgrow>
    </rizui_card>
  </div>
</template>

<script setup>
/*
 *  组件逻辑概览
 *  1. props / emit      — 与父组件 ConfigPanel 通信
 *  2. tabTheme          — 当前 Tab 主题色（#55cc99 初音绿）
 *  3. opacityPercent    — 透明度 computed：内部 0-1 ↔ UI 10-100%
 *  4. formatTime        — 秒数 → MM:SS 格式化
 */
import { computed, ref, watch, onMounted, onBeforeUnmount } from 'vue'
import { rizui_card, rizui_cfgrow, rizui_switch, rizui_slider, rizui_timeline, rizui_colorpicker, rizui_text, rizui_button, rizui_infobox } from 'riz-ui'
import { resolveAssetUrl } from '@/utils/asset'

const props = defineProps({ pickResultDialog: Object })
const emit = defineEmits(['update:pickResultDialog'])

/* Tab 主题色 */
const tabTheme = '#55cc99'

/*
 * 透明度转换：config 中存储为 0-1 小数（panelOpacity），UI 滑条使用 10-100 整数。
 * rizui_slider 的 @update:model-value 中直接 $event/100 转回小数并 emit。
 */
const opacityPercent = computed(() => Math.round((props.pickResultDialog.panelOpacity || 0.9) * 100))

/* 结果暂留浮窗透明度：config 存 0-1，UI 显示 10-100% */
const lastResultOpacityPercent = computed(() =>
  Math.round((props.pickResultDialog.lastResultOpacity ?? 0.9) * 100)
)

/* 自动关闭时长显示：0 表示不自动关闭 */
const autoCloseDisplay = computed(() => {
  const seconds = Number(props.pickResultDialog.lastResultAutoCloseSeconds) || 0
  return seconds <= 0 ? '不自动关闭' : `${seconds}s`
})

/**
 * 将秒数格式化为分秒展示格式 (MM:SS)。
 * @param {number} sec - 秒数
 * @returns {string} 格式化时间字符串
 */
function formatTime(sec) {
  const s = Math.max(0, Math.round(sec || 0))
  const m = Math.floor(s / 60)
  const rs = s % 60
  return `${m}:${String(rs).padStart(2, '0')}`
}

/* ============================================================================
 * WebAudio 试听引擎（BGM 与抽取音效共用）
 *
 * 为什么不再用裸 HTMLAudioElement：
 *   1. audio.volume 只能整体赋值，无法做平滑淡入淡出；
 *   2. 播放中修改音量不会实时生效，必须停止后重播；
 *   3. audio.volume 是线性振幅，低音量段听感变化过陡。
 * WebAudio 可用 GainNode 的线性/指数 ramp 精确控制包络，并与后端
 * AudioFader.PercentToGain 的平方律保持一致。
 * ========================================================================== */

/* 单例 AudioContext（懒创建，必须在用户手势内首次创建/恢复） */
let previewCtx = null
/* 当前正在播放的 source 与增益节点 */
let previewSource = null
let previewGain = null
/* 已解码音频缓存：key = customId，value = AudioBuffer */
const previewBufferCache = new Map()
/* 当前试听归属：'bgm' | 'gacha' | null */
let previewOwner = null

/**
 * 百分比 → 线性增益，与后端 `AudioFader.PercentToGain` 保持一致（平方律）。
 * @param {number} percent - 音量百分比（0-100）
 * @returns {number} 线性增益（0-1）
 */
function percentToGain(percent) {
  const p = Math.max(0, Math.min(100, Number(percent) || 0)) / 100
  return p * p
}

/**
 * 确保 AudioContext 可用；首次调用需处于用户手势内，否则 Chromium 会挂起。
 * @returns {Promise<AudioContext>}
 */
async function ensureAudioContext() {
  if (!previewCtx) {
    const Ctor = window.AudioContext || window.webkitAudioContext
    previewCtx = new Ctor()
  }
  if (previewCtx.state === 'suspended') {
    try { await previewCtx.resume() } catch (_) { /* 忽略恢复失败 */ }
  }
  return previewCtx
}

/**
 * 将 data URL 解码为 AudioBuffer，并按 customId 缓存，避免重复解码。
 * @param {string} dataUrl - 音频 Data URL
 * @param {string} cacheKey - 缓存键（customId）
 * @returns {Promise<AudioBuffer>}
 */
async function decodePreviewBuffer(dataUrl, cacheKey) {
  if (cacheKey && previewBufferCache.has(cacheKey)) {
    return previewBufferCache.get(cacheKey)
  }
  const ctx = await ensureAudioContext()
  const response = await fetch(dataUrl)
  const arrayBuffer = await response.arrayBuffer()
  const audioBuffer = await ctx.decodeAudioData(arrayBuffer)
  if (cacheKey) previewBufferCache.set(cacheKey, audioBuffer)
  return audioBuffer
}

/**
 * 停止当前试听，可按淡出时长平滑渐出后再切断。
 * @param {number} [fadeSec=0] - 淡出秒数；0 表示立即停止
 */
function stopPreviewWithFade(fadeSec = 0) {
  if (!previewSource || !previewCtx) {
    resetOwnerState(null)
    return
  }
  const ctx = previewCtx
  const src = previewSource
  const gain = previewGain
  const prevOwner = previewOwner
  previewSource = null
  previewGain = null
  previewOwner = null

  try {
    if (gain && fadeSec > 0) {
      const now = ctx.currentTime
      gain.gain.cancelScheduledValues(now)
      gain.gain.setValueAtTime(gain.gain.value, now)
      gain.gain.linearRampToValueAtTime(0, now + fadeSec)
      src.stop(now + fadeSec + 0.02)
    } else {
      src.stop()
    }
  } catch (_) {
    /* 已停止则忽略 */
  }
  resetOwnerState(prevOwner)
}

/* 按归属复位对应试听按钮的播放状态 */
function resetOwnerState(owner) {
  if (owner === 'bgm') previewPlaying.value = false
  else if (owner === 'gacha') gachaPreviewPlaying.value = false
  else {
    previewPlaying.value = false
    gachaPreviewPlaying.value = false
  }
}

/**
 * 播放一段已解码音频，带淡入与起始位置。
 * @param {'bgm'|'gacha'} owner - 归属（决定读取哪组音量/淡变配置）
 * @param {AudioBuffer} buffer - 已解码音频
 * @param {number} startSec - 起始播放位置（秒）
 * @param {number} volumePercent - 目标音量百分比
 * @param {number} fadeInSec - 淡入秒数
 * @param {() => void} onEnded - 播放结束回调
 */
async function playPreviewBuffer(owner, buffer, startSec, volumePercent, fadeInSec, onEnded) {
  const ctx = await ensureAudioContext()
  const source = ctx.createBufferSource()
  source.buffer = buffer
  source.loop = false

  const gain = ctx.createGain()
  source.connect(gain)
  gain.connect(ctx.destination)

  previewSource = source
  previewGain = gain
  previewOwner = owner

  const target = percentToGain(volumePercent)
  const now = ctx.currentTime
  gain.gain.cancelScheduledValues(now)
  if (fadeInSec > 0) {
    gain.gain.setValueAtTime(0, now)
    gain.gain.linearRampToValueAtTime(target, now + fadeInSec)
  } else {
    gain.gain.setValueAtTime(target, now)
  }

  source.onended = () => {
    /* 仅当仍是当前 source 时复位（避免旧实例回调干扰新播放） */
    if (previewSource === source) {
      previewSource = null
      previewGain = null
      previewOwner = null
      onEnded?.()
    }
  }

  const offset = Math.max(0, Math.min(Number(startSec) || 0, Math.max(0, buffer.duration - 0.05)))
  source.start(now, offset)
}

/**
 * 运行期平滑更新当前试听的目标音量（防爆音的短 ramp）。
 * @param {number} volumePercent - 新的音量百分比
 */
function applyLiveVolume(volumePercent) {
  if (!previewGain || !previewCtx || !previewSource) return
  const ctx = previewCtx
  const target = percentToGain(volumePercent)
  const now = ctx.currentTime
  previewGain.gain.cancelScheduledValues(now)
  previewGain.gain.setValueAtTime(previewGain.gain.value, now)
  previewGain.gain.linearRampToValueAtTime(target, now + 0.08)
}

/* ---- BGM 管理：上传 / 时长同步 / 试听 ---- */

/* 当前 BGM 资源信息（从 customs/ 拉取：id、文件名、时长） */
const bgmInfo = ref(null)
/* BGM 试听用 data URL */
const bgmPreviewUrl = ref('')
/* 是否正在上传 */
const bgmUploading = ref(false)
/* 隐藏的音频文件选择框（供 rizui_button 触发） */
const bgmFileInput = ref(null)
/* 试听播放状态（音频实例由 WebAudio 引擎统一管理） */
const previewPlaying = ref(false)

/* 是否已上传背景音乐（决定 BGM 调整项是否可用） */
const hasBgm = computed(() => !!props.pickResultDialog.bgmCustomId)
/* BGM 时长（秒），来自 customs 资源的 duration 字段 */
const bgmDuration = computed(() => Number(bgmInfo.value?.duration) || 0)
/* 时间轴最大秒数：跟随音乐时长（至少 1s，无 BGM 时回退 120s） */
const bgmMaxTime = computed(() => Math.max(1, Math.ceil(bgmDuration.value || 120)))
/* 起始位置钳制：不超过音乐时长（防止切歌后越界） */
const bgmStartClamped = computed(() => {
  const t = Number(props.pickResultDialog.bgmStartTime) || 0
  return Math.min(t, bgmMaxTime.value)
})

/* 文本框显示：已上传 → 文件名；未上传 → 占位提示 */
const bgmDisplay = computed(() => bgmInfo.value?.fileName || props.pickResultDialog.bgmCustomId || '')
const bgmPlaceholder = computed(() => hasBgm.value ? '已上传背景音乐' : '请上传背景音乐')

/* 背景音乐行 hint：状态 + 时长 */
const bgmHint = computed(() => hasBgm.value
  ? `已上传：${bgmInfo.value?.fileName || ''}（时长 ${formatTime(bgmDuration.value)}）`
  : '请先上传背景音乐，上传后可调整音量、起始位置与淡入淡出')

/* 播放开关 hint：未上传时提示先上传 */
const playMusicHint = computed(() => hasBgm.value
  ? '抽取时播放完整的背景音乐'
  : '请先上传背景音乐后才能启用')

/**
 * 按 bgmCustomId 从 customs/ 拉取 BGM 元数据，并缓存试听 data URL。
 */
async function loadBgmInfo() {
  const id = props.pickResultDialog.bgmCustomId
  if (!id) { bgmInfo.value = null; bgmPreviewUrl.value = ''; return }
  try {
    const c = await window.configPanelApi?.getCustom?.({ id })
    if (c) {
      let duration = Number(c.duration) || 0
      const dataUrl = (c.base64 && c.mimeType) ? `data:${c.mimeType};base64,${c.base64}` : ''
      bgmPreviewUrl.value = dataUrl
      /* 兼容旧资源：duration 字段缺失（0）时用音频元数据补测时长 */
      if (!duration && dataUrl) {
        try {
          const probe = await probeAudio(dataUrl)
          duration = probe.duration || 0
        } catch (_) { /* 补测失败则维持 0，时间轴回退默认范围 */ }
      }
      bgmInfo.value = { id: c.id, fileName: c.fileName || '', duration }
      /* 新时长小于当前起始位置时回退到 0 */
      const max = Math.max(1, Math.ceil(duration || 0))
      if (Number(props.pickResultDialog.bgmStartTime) > max) {
        emit('update:pickResultDialog', { ...props.pickResultDialog, bgmStartTime: 0 })
      }
    } else {
      bgmInfo.value = null
      bgmPreviewUrl.value = ''
    }
  } catch (_) {
    bgmInfo.value = null
    bgmPreviewUrl.value = ''
  }
}

/* 组件挂载时加载 BGM 与抽取音效信息，引用变化时重新加载 */
onMounted(() => {
  loadBgmInfo()
  loadGachaInfo()
})
watch(() => props.pickResultDialog.bgmCustomId, () => { loadBgmInfo() })
watch(() => props.pickResultDialog.gachaSoundCustomId, () => { loadGachaInfo() })

/**
 * 利用 HTMLAudioElement 探针探测音频时长与可解码性。
 * @param {string} dataUrl - 音频 Data URL
 * @returns {Promise<{duration: number}>}
 */
function probeAudio(dataUrl) {
  return new Promise((resolve, reject) => {
    const audio = new Audio()
    audio.preload = 'metadata'
    audio.onloadedmetadata = () => {
      const duration = Number.isFinite(audio.duration) ? audio.duration : 0
      audio.src = ''
      resolve({ duration })
    }
    audio.onerror = () => { audio.src = ''; reject(new Error('音频解码失败，请更换文件')) }
    audio.src = dataUrl
  })
}

/**
 * 处理背景音乐文件选择：格式校验、时长解析与内存暂存。
 * @param {Event} e - 文件变更事件
 */
async function handleBgmPick(e) {
  const file = e.target.files[0]
  if (!file) return
  const ext = (file.name.split('.').pop() || '').toLowerCase()
  const audioExts = ['mp3', 'ogg', 'wav', 'm4a', 'flac', 'aac']
  if (!audioExts.includes(ext) && !String(file.type || '').startsWith('audio/')) {
    console.error('不支持的音频格式:', file.name, file.type)
    e.target.value = ''
    return
  }
  const reader = new FileReader()
  reader.onload = async (ev) => {
    const dataUrl = ev.target.result
    bgmUploading.value = true
    try {
      /* 校验可解码性 + 获取时长 */
      const { duration } = await probeAudio(dataUrl)
      if (!duration || !Number.isFinite(duration)) throw new Error('无法解析音频时长')
      const semicolon = dataUrl.indexOf(';')
      const comma = dataUrl.indexOf(',')
      const mime = semicolon > 5 ? dataUrl.slice(5, semicolon) : (file.type || 'audio/mpeg')
      const base64 = comma >= 0 ? dataUrl.slice(comma + 1) : ''
      const res = await window.configPanelApi?.saveCustomStaged?.({
        fileName: file.name || 'bgm',
        mimeType: mime,
        purpose: 'bgm',
        base64,
        duration: Math.round(duration * 10) / 10
      })
      if (res?.ok && res.id) {
        /* 同步写入 BGM 信息：文本框立即显示文件名，无需等待异步重新加载 */
        bgmInfo.value = {
          id: res.id,
          fileName: file.name || 'bgm',
          duration: Math.round(duration * 10) / 10
        }
        emit('update:pickResultDialog', { ...props.pickResultDialog, bgmCustomId: res.id, playMusic: true })
      } else {
        console.error('暂存背景音乐失败', res)
      }
    } catch (error) {
      console.error('背景音乐上传失败', error)
    } finally {
      bgmUploading.value = false
      e.target.value = ''
    }
  }
  reader.onerror = () => { console.error('读取音频文件失败'); e.target.value = '' }
  reader.readAsDataURL(file)
}

/**
 * 移除背景音乐关联并重置播放状态。
 */
function removeBgm() {
  stopPreview()
  const oldId = props.pickResultDialog.bgmCustomId
  bgmInfo.value = null
  bgmPreviewUrl.value = ''
  /* 仅解除引用，保留播放开关状态；同时清理磁盘上的旧资源，避免下次启动被自动回绑复活 */
  emit('update:pickResultDialog', { ...props.pickResultDialog, bgmCustomId: '' })
  if (oldId) window.configPanelApi?.deleteCustom?.({ id: oldId })
}

/**
 * 切换背景音乐试听回放（WebAudio 实现，支持淡入与起始位置）。
 */
async function previewBgm() {
  if (previewPlaying.value) { stopPreview(); return }
  if (!props.pickResultDialog.bgmCustomId) return
  if (!bgmPreviewUrl.value) await loadBgmInfo()
  if (!bgmPreviewUrl.value) return

  // 若音效试听正在播放，先切断，避免两条试听叠加
  stopPreviewWithFade(0)

  try {
    const buffer = await decodePreviewBuffer(bgmPreviewUrl.value, props.pickResultDialog.bgmCustomId)
    const fadeSec = Math.max(0, Number(props.pickResultDialog.bgmFadeDuration) || 0)
    await playPreviewBuffer(
      'bgm',
      buffer,
      Number(bgmStartClamped.value) || 0,
      props.pickResultDialog.musicVolume ?? 60,
      fadeSec,
      () => { previewPlaying.value = false }
    )
    previewPlaying.value = true
  } catch (e) {
    console.error('背景音乐试听失败', e)
  }
}

/* ---- 抽取音效管理：上传 / 试听（与 BGM 同一 customs 资源机制） ---- */

/* 当前抽取音效资源信息（从 customs/ 拉取：id、文件名） */
const gachaInfo = ref(null)
/* 抽取音效试听用 data URL */
const gachaPreviewUrl = ref('')
/* 是否正在上传 */
const gachaUploading = ref(false)
/* 隐藏的音频文件选择框 */
const gachaFileInput = ref(null)
/* 试听播放状态（音频实例由 WebAudio 引擎统一管理） */
const gachaPreviewPlaying = ref(false)

/* 是否已上传抽取音效（决定开关/音量是否可用） */
const hasGachaSound = computed(() => !!props.pickResultDialog.gachaSoundCustomId)

/* 文本框 / hint 显示 */
const gachaDisplay = computed(() => gachaInfo.value?.fileName || props.pickResultDialog.gachaSoundCustomId || '')
const gachaPlaceholder = computed(() => hasGachaSound.value ? '已上传抽取音效' : '请上传抽取音效（默认无）')
const gachaHint = computed(() => hasGachaSound.value
  ? `已上传：${gachaInfo.value?.fileName || ''}`
  : '请先上传抽取音效，上传后可播放、调整音量')
const playGachaHint = computed(() => hasGachaSound.value
  ? '抽取时播放短促的提示音'
  : '请先上传抽取音效后才能启用')

/**
 * 按 gachaSoundCustomId 从 customs/ 拉取抽取音效信息并缓存试听 data URL。
 */
async function loadGachaInfo() {
  const id = props.pickResultDialog.gachaSoundCustomId
  if (!id) { gachaInfo.value = null; gachaPreviewUrl.value = ''; return }
  try {
    const c = await window.configPanelApi?.getCustom?.({ id })
    if (c) {
      gachaInfo.value = { id: c.id, fileName: c.fileName || '' }
      gachaPreviewUrl.value = (c.base64 && c.mimeType) ? `data:${c.mimeType};base64,${c.base64}` : ''
    } else {
      gachaInfo.value = null
      gachaPreviewUrl.value = ''
    }
  } catch (_) {
    gachaInfo.value = null
    gachaPreviewUrl.value = ''
  }
}

/**
 * 处理抽取音效文件选择与暂存。
 * @param {Event} e - 文件变更事件
 */
async function handleGachaPick(e) {
  const file = e.target.files[0]
  if (!file) return
  const ext = (file.name.split('.').pop() || '').toLowerCase()
  const audioExts = ['mp3', 'ogg', 'wav', 'm4a', 'flac', 'aac']
  if (!audioExts.includes(ext) && !String(file.type || '').startsWith('audio/')) {
    console.error('不支持的音频格式:', file.name, file.type)
    e.target.value = ''
    return
  }
  const reader = new FileReader()
  reader.onload = async (ev) => {
    const dataUrl = ev.target.result
    gachaUploading.value = true
    try {
      /* 校验可解码性 */
      await probeAudio(dataUrl)
      const semicolon = dataUrl.indexOf(';')
      const comma = dataUrl.indexOf(',')
      const mime = semicolon > 5 ? dataUrl.slice(5, semicolon) : (file.type || 'audio/wav')
      const base64 = comma >= 0 ? dataUrl.slice(comma + 1) : ''
      const res = await window.configPanelApi?.saveCustomStaged?.({
        fileName: file.name || 'gacha-sound',
        mimeType: mime,
        purpose: 'gacha-sound',
        base64
      })
      if (res?.ok && res.id) {
        /* 同步写入信息：文本框立即显示文件名 */
        gachaInfo.value = { id: res.id, fileName: file.name || 'gacha-sound' }
        emit('update:pickResultDialog', { ...props.pickResultDialog, gachaSoundCustomId: res.id, defaultPlayGachaSound: true })
      } else {
        console.error('暂存抽取音效失败', res)
      }
    } catch (error) {
      console.error('抽取音效上传失败', error)
    } finally {
      gachaUploading.value = false
      e.target.value = ''
    }
  }
  reader.onerror = () => { console.error('读取音频文件失败'); e.target.value = '' }
  reader.readAsDataURL(file)
}

/**
 * 移除抽取音效并清空播放状态。
 */
function removeGachaSound() {
  stopGachaPreview()
  const oldId = props.pickResultDialog.gachaSoundCustomId
  gachaInfo.value = null
  gachaPreviewUrl.value = ''
  /* 仅解除引用，保留播放开关状态；同时清理磁盘上的旧资源，避免下次启动被自动回绑复活 */
  emit('update:pickResultDialog', { ...props.pickResultDialog, gachaSoundCustomId: '' })
  if (oldId) window.configPanelApi?.deleteCustom?.({ id: oldId })
}

/**
 * 试听自定义抽取音效（WebAudio 实现，支持音量实时生效）。
 */
async function previewGachaSound() {
  if (gachaPreviewPlaying.value) { stopGachaPreview(); return }
  if (!props.pickResultDialog.gachaSoundCustomId) return
  if (!gachaPreviewUrl.value) await loadGachaInfo()
  if (!gachaPreviewUrl.value) return

  // 若背景音乐试听正在播放，先切断，避免两条试听叠加
  stopPreviewWithFade(0)

  try {
    const buffer = await decodePreviewBuffer(gachaPreviewUrl.value, props.pickResultDialog.gachaSoundCustomId)
    await playPreviewBuffer(
      'gacha',
      buffer,
      0,
      props.pickResultDialog.soundVolume ?? 80,
      0,
      () => { gachaPreviewPlaying.value = false }
    )
    gachaPreviewPlaying.value = true
  } catch (e) {
    console.error('抽取音效试听失败', e)
  }
}

/**
 * 停止抽取音效试听。
 */
function stopGachaPreview() {
  if (previewOwner === 'gacha') stopPreviewWithFade(0)
  else gachaPreviewPlaying.value = false
}

/**
 * 停止背景音乐试听（按配置的淡出时长平滑渐出）。
 */
function stopPreview() {
  if (previewOwner === 'bgm') {
    const fadeSec = Math.max(0, Number(props.pickResultDialog.bgmFadeDuration) || 0)
    stopPreviewWithFade(fadeSec)
  } else {
    previewPlaying.value = false
  }
}

/* 音量实时生效：试听过程中拖动音量滑块，平滑跟随（无需停止重播） */
watch(() => props.pickResultDialog.musicVolume, (v) => {
  if (previewOwner === 'bgm') applyLiveVolume(v)
})
watch(() => props.pickResultDialog.soundVolume, (v) => {
  if (previewOwner === 'gacha') applyLiveVolume(v)
})

/* 组件卸载时停止试听并释放 AudioContext */
onBeforeUnmount(() => {
  stopPreviewWithFade(0, true)
  if (previewCtx) {
    try { previewCtx.close() } catch (_) { /* 忽略 */ }
    previewCtx = null
  }
  previewBufferCache.clear()
})
</script>

<style scoped>
/* ===== 主题色 #55cc99 ===== */
.tab-page {
  animation: slide-in 0.3s cubic-bezier(0.25, 0, 0.25, 1);
}
@keyframes slide-in {
  from { opacity: 0; transform: translateX(24px); }
  to   { opacity: 1; transform: translateX(0); }
}

/* ===== 滚动条 ===== */
::-webkit-scrollbar {
  width: 6px;
  height: 6px;
}
::-webkit-scrollbar-track {
  background: transparent;
}
::-webkit-scrollbar-thumb {
  background: rgba(85, 204, 153, 0.35);
  border-radius: 3px;
}
::-webkit-scrollbar-thumb:hover {
  background: rgba(85, 204, 153, 0.55);
}
::-webkit-scrollbar-button {
  display: none;
}
::-webkit-scrollbar-corner {
  background: transparent;
}

/* ===== 试听按钮 ===== */
.preview-btn {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 4px 12px;
  border: 1.5px solid;
  border-radius: 999px;
  background: transparent;
  font-size: 11px;
  font-weight: 600;
  cursor: pointer;
  font-family: inherit;
  transition: background 0.15s, opacity 0.15s;
}
.preview-btn:hover {
  opacity: 0.75;
}
.preview-btn:active {
  opacity: 0.55;
}
.preview-btn i {
  font-size: 10px;
}
.preview-btn:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}

/* ===== 背景音乐上传行 ===== */
.bgm-picker-row {
  display: flex;
  gap: 8px;
  align-items: center;
  width: 100%;
}
.bgm-picker-row > * {
  flex-shrink: 0;
}

</style>
