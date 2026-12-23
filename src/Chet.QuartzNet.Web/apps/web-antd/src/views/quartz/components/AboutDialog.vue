<script setup lang="ts">
import { computed } from 'vue';

import { Modal } from 'ant-design-vue';

import { $t } from '#/locales';

defineOptions({
  name: 'AboutDialog',
});

const props = defineProps<{
  open: boolean;
}>();

const emit = defineEmits<{
  'update:open': [value: boolean];
}>();

const techStack = ['Quartz.NET', '.NET', 'Vue 3', 'Ant Design Vue'];

const version = computed(
  () => import.meta.env.VITE_APP_VERSION || '2.8.1',
);
const year = new Date().getFullYear();
const logo = `${import.meta.env.BASE_URL}icon.svg`;

function close() {
  emit('update:open', false);
}
</script>

<template>
  <Modal
    :open="props.open"
    :title="$t('page.quartz.about.title')"
    :footer="null"
    width="460px"
    centered
    destroy-on-close
    wrap-class-name="quartz-about-modal"
    @cancel="close"
  >
    <div class="about">
      <div class="about__hero">
        <div class="about__logo-wrap">
          <img :src="logo" alt="Chet.QuartzNet.UI" class="about__logo" />
        </div>
        <div class="about__title">{{ $t('page.quartz.about.appName') }}</div>
        <span class="about__version">v{{ version }}</span>
        <p class="about__desc">{{ $t('page.quartz.about.description') }}</p>
      </div>

      <div class="about__meta">
        <div class="about__row">
          <span class="about__label">{{ $t('page.quartz.about.techStack') }}</span>
          <div class="about__tags">
            <span v-for="tech in techStack" :key="tech" class="about__tag">
              {{ tech }}
            </span>
          </div>
        </div>
        <div class="about__row">
          <span class="about__label">{{ $t('page.quartz.about.license') }}</span>
          <span class="about__license">{{ $t('page.quartz.about.licenseValue') }}</span>
        </div>
      </div>

      <div class="about__copyright">
        {{ $t('page.quartz.about.copyright', { year }) }}
      </div>
    </div>
  </Modal>
</template>

<style scoped lang="less">
.about {
  padding-top: 2px;
  color: hsl(var(--foreground));
}

.about__hero {
  display: flex;
  flex-direction: column;
  align-items: center;
  padding: 22px 16px 18px;
  text-align: center;
  border: 1px solid hsl(var(--border) / 0.7);
  border-radius: 12px;
  background:
    radial-gradient(circle at 50% 0%, hsl(var(--primary) / 0.14), transparent 62%),
    hsl(var(--muted) / 0.35);
}

.about__logo-wrap {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 64px;
  height: 64px;
  border: 1px solid hsl(var(--border) / 0.6);
  border-radius: 16px;
  background: hsl(var(--card));
  box-shadow: 0 4px 12px hsl(var(--foreground) / 0.08);
}

.about__logo {
  width: 46px;
  height: 46px;
  object-fit: contain;
}

.about__title {
  margin-top: 12px;
  font-size: 19px;
  font-weight: 600;
  line-height: 1.35;
  letter-spacing: 0.2px;
}

.about__version {
  margin-top: 6px;
  padding: 1px 10px;
  font-size: 12px;
  font-weight: 500;
  line-height: 20px;
  color: hsl(var(--primary));
  border: 1px solid hsl(var(--primary) / 0.25);
  border-radius: 999px;
  background: hsl(var(--primary) / 0.08);
}

.about__desc {
  max-width: 340px;
  margin: 12px 0 0;
  font-size: 13px;
  line-height: 1.7;
  color: hsl(var(--muted-foreground));
}

.about__meta {
  margin-top: 12px;
  padding: 4px 14px;
  border: 1px solid hsl(var(--border) / 0.7);
  border-radius: 12px;
  background: hsl(var(--card));
}

.about__row {
  display: flex;
  align-items: center;
  gap: 16px;
  padding: 10px 0;
  font-size: 13px;

  & + & {
    border-top: 1px solid hsl(var(--border) / 0.6);
  }
}

.about__label {
  flex-shrink: 0;
  width: 64px;
  color: hsl(var(--muted-foreground));
}

.about__tags {
  display: flex;
  flex: 1;
  flex-wrap: wrap;
  gap: 6px;
}

.about__tag {
  padding: 1px 9px;
  font-size: 12px;
  line-height: 20px;
  color: hsl(var(--foreground) / 0.85);
  border: 1px solid hsl(var(--border));
  border-radius: 6px;
  background: hsl(var(--muted) / 0.5);
}

.about__license {
  padding: 1px 9px;
  font-size: 12px;
  font-weight: 500;
  line-height: 20px;
  color: hsl(var(--foreground) / 0.85);
  border: 1px solid hsl(var(--border));
  border-radius: 6px;
  background: hsl(var(--muted) / 0.5);
}

.about__copyright {
  margin-top: 14px;
  padding-top: 12px;
  font-size: 12px;
  text-align: center;
  color: hsl(var(--muted-foreground) / 0.85);
  border-top: 1px dashed hsl(var(--border) / 0.7);
}
</style>
