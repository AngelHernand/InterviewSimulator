# Estima la frecuencia fundamental (F0) media de cada voz para clasificar el
# registro sin depender del oido de nadie.
#
# Metodo: autocorrelacion por tramos de 40 ms sobre los tramos sonoros (los que
# superan un umbral de energia). Se toma la MEDIANA de las estimaciones, que es
# robusta a los errores de octava tipicos de este metodo.
#
# Referencia de registros en habla adulta (rangos ampliamente reportados en la
# literatura de fonetica): masculino ~85-180 Hz, femenino ~165-255 Hz.
# La franja 165-180 es ambigua: ahi el metodo no decide y hay que escuchar.

import sys, glob, os, wave
import numpy as np

F0_MIN, F0_MAX = 70, 320


def leer_wav(ruta):
    with wave.open(ruta, "rb") as w:
        n_canales = w.getnchannels()
        ancho = w.getsampwidth()
        frec = w.getframerate()
        crudo = w.readframes(w.getnframes())

    if ancho != 2:
        raise ValueError(f"Se esperaba PCM de 16 bits, vino de {ancho * 8}")

    x = np.frombuffer(crudo, dtype=np.int16).astype(np.float64)
    if n_canales > 1:
        x = x.reshape(-1, n_canales).mean(axis=1)
    return x / 32768.0, frec


def f0_tramo(tramo, frec):
    """F0 de un tramo por autocorrelacion; None si no hay periodicidad clara."""
    tramo = tramo - tramo.mean()
    if np.sqrt((tramo ** 2).mean()) < 0.01:      # silencio o ruido de fondo
        return None

    corr = np.correlate(tramo, tramo, mode="full")[len(tramo) - 1:]
    if corr[0] <= 0:
        return None
    corr /= corr[0]

    lag_min = int(frec / F0_MAX)
    lag_max = min(int(frec / F0_MIN), len(corr) - 1)
    if lag_max <= lag_min:
        return None

    ventana = corr[lag_min:lag_max]
    lag = int(np.argmax(ventana)) + lag_min

    # Un pico bajo significa que no hay periodo claro: probablemente no es voz.
    if corr[lag] < 0.3:
        return None
    return frec / lag


def f0_mediana(ruta):
    x, frec = leer_wav(ruta)
    largo = int(0.040 * frec)          # tramos de 40 ms
    salto = largo // 2                 # 50 % de solapamiento

    valores = [f0 for i in range(0, len(x) - largo, salto)
               if (f0 := f0_tramo(x[i:i + largo], frec)) is not None]

    if len(valores) < 20:
        return None, 0
    return float(np.median(valores)), len(valores)


def clasificar(f0):
    if f0 is None:
        return "sin datos"
    if f0 < 165:
        return "MASCULINO"
    if f0 > 190:
        return "FEMENINO"
    return "ambiguo (hay que escucharlo)"


def main():
    patron = sys.argv[1] if len(sys.argv) > 1 else "*.wav"
    archivos = sorted(glob.glob(patron))
    if not archivos:
        print("Sin archivos que analizar:", patron)
        return

    print(f"{'archivo':<28} {'F0 mediana':>11}  {'tramos':>7}  registro")
    print("-" * 70)
    for ruta in archivos:
        f0, n = f0_mediana(ruta)
        texto = f"{f0:7.1f} Hz" if f0 else "     ---"
        print(f"{os.path.basename(ruta):<28} {texto:>11}  {n:>7}  {clasificar(f0)}")


if __name__ == "__main__":
    main()
