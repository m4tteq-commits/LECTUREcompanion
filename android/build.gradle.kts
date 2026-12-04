// AGP 9 ships with built-in Kotlin. The `org.jetbrains.kotlin.android` plugin
// must NOT be applied. To use a newer Kotlin/KSP than the AGP default, the
// versions are declared on the buildscript classpath, as documented by Google.
buildscript {
    repositories {
        google()
        mavenCentral()
    }
    dependencies {
        classpath("org.jetbrains.kotlin:kotlin-gradle-plugin:2.4.21")
        classpath("com.google.devtools.ksp:symbol-processing-gradle-plugin:2.3.12")
    }
}

plugins {
    id("com.android.application") version "9.3.1" apply false
    id("com.android.library") version "9.3.1" apply false
    id("org.jetbrains.kotlin.plugin.compose") version "2.4.21" apply false
}
