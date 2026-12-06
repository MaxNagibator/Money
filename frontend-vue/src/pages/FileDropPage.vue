<script setup lang="ts">
import { ref } from 'vue'
import { fileDropFetch } from '@/platform/http'

interface StoredFile {
  id: string
  name: string
  size: number
}

const key = ref('')
const ready = ref(false)
const busy = ref(false)
const message = ref('')
const files = ref<StoredFile[]>([])
const selected = ref<File | null>(null)
const picker = ref<HTMLInputElement | null>(null)

async function request(method = 'GET', id = '', body?: FormData) {
  const response = await fileDropFetch(key.value, method, id, body)

  if (!response.ok) {
    if (response.status === 401) {
      resetList()
      throw new Error('Проверьте ключ доступа.')
    }

    throw new Error(`Запрос завершился с ошибкой (${response.status}).`)
  }

  return response
}

function resetList() {
  ready.value = false
  files.value = []
}

async function run(action: () => Promise<void>) {
  busy.value = true
  message.value = ''
  try {
    await action()
  } catch (error) {
    message.value = error instanceof Error ? error.message : 'Не удалось выполнить запрос.'
  } finally {
    busy.value = false
  }
}

async function refresh() {
  files.value = await (await request()).json() as StoredFile[]
  ready.value = true
}

function chooseFile(event: Event) {
  selected.value = (event.target as HTMLInputElement).files?.[0] ?? null
}

async function upload() {
  if (!selected.value) return
  if (selected.value.size > 25 * 1024 * 1024) {
    message.value = 'Размер файла превышает 25 МБ.'
    return
  }

  const body = new FormData()
  body.append('file', selected.value)
  await request('POST', '', body)
  selected.value = null
  if (picker.value) picker.value.value = ''
  await refresh()
}

async function download(file: StoredFile) {
  const blob = await (await request('GET', file.id)).blob()
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = file.name
  link.click()
  window.setTimeout(() => URL.revokeObjectURL(url), 1000)
}

function remove(id?: string) {
  if (!id && !window.confirm('Удалить все загруженные файлы?')) return
  return run(async () => {
    await request('DELETE', id)
    await refresh()
  })
}
</script>

<template>
  <section class="file-drop">
    <form
      class="controls"
      @submit.prevent="run(refresh)"
    >
      <label for="file-drop-key">Ключ доступа
        <input
          id="file-drop-key"
          v-model="key"
          type="password"
          autocomplete="off"
          required
          :disabled="busy"
          @input="resetList"
        >
      </label>
      <button
        type="submit"
        :disabled="busy"
      >
        Показать файлы
      </button>
    </form>

    <p
      v-if="message"
      role="alert"
    >
      {{ message }}
    </p>
    <p
      v-if="busy"
      role="status"
    >
      Выполняется запрос…
    </p>

    <template v-if="ready">
      <form
        class="controls"
        @submit.prevent="run(upload)"
      >
        <label for="file-drop-picker">Файл до 25 МБ
          <input
            id="file-drop-picker"
            ref="picker"
            type="file"
            :disabled="busy"
            @change="chooseFile"
          >
        </label>
        <button
          type="submit"
          :disabled="busy || !selected"
        >
          Загрузить
        </button>
      </form>

      <p v-if="!files.length">
        Файлов пока нет.
      </p>
      <template v-else>
        <ul>
          <li
            v-for="file in files"
            :key="file.id"
            class="controls"
          >
            <span class="filename">{{ file.name }} · {{ file.size.toLocaleString('ru-RU') }} Б</span>
            <button
              type="button"
              :disabled="busy"
              @click="run(() => download(file))"
            >
              Скачать
            </button>
            <button
              type="button"
              :disabled="busy"
              @click="remove(file.id)"
            >
              Удалить
            </button>
          </li>
        </ul>
        <button
          type="button"
          :disabled="busy"
          @click="remove()"
        >
          Удалить всё
        </button>
      </template>
    </template>
  </section>
</template>

<style scoped>
.file-drop,
label {
  display: grid;
  gap: 0.5rem;
}

.file-drop {
  justify-items: start;
  gap: 1rem;
}

.controls {
  display: flex;
  flex-wrap: wrap;
  align-items: end;
  gap: 0.75rem;
}

input,
button {
  color: inherit;
  font: inherit;
  background: transparent;
  border: 1px solid currentColor;
  border-radius: 0.375rem;
  padding: 0.375rem 0.625rem;
}

button:not(:disabled) {
  cursor: pointer;
}

button:disabled {
  opacity: 0.6;
}

ul {
  display: grid;
  gap: 0.75rem;
  padding: 0;
  margin: 0;
}

.filename {
  overflow-wrap: anywhere;
}
</style>
