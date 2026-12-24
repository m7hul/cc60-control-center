// SPDX-License-Identifier: GPL-2.0+
/* Minimal Clevo DCHU (ACPI CLV0001) driver.
 * DSM UUID confirmed in InsydeDCHU.dll; command numbers and encodings
 * follow tuxedo-drivers (GPL-2.0+, TUXEDO Computers GmbH). */
#include <linux/acpi.h>
#include <linux/module.h>
#include <linux/platform_device.h>
#include <linux/string.h>

static const guid_t dchu_guid = GUID_INIT(0x93f224e4, 0xfbdc, 0x4bbf,
	0xad, 0xd6, 0xdb, 0x71, 0xbd, 0xc0, 0xaf, 0xad);

static int dchu(struct device *dev, u8 cmd, u32 arg, u32 *res)
{
	union acpi_object val = { .integer = { ACPI_TYPE_INTEGER, arg } };
	union acpi_object pkg = { .package = { ACPI_TYPE_PACKAGE, 1, &val } };
	union acpi_object *out;
	int ret = 0;

	out = acpi_evaluate_dsm(ACPI_HANDLE(dev), &dchu_guid, 0, cmd, &pkg);
	if (!out)
		return -EIO;
	if (res) {
		if (out->type == ACPI_TYPE_INTEGER)
			*res = out->integer.value;
		else
			ret = -EPROTO;
	}
	ACPI_FREE(out);
	return ret;
}

static ssize_t fan_show(struct device *dev, u8 cmd, char *buf)
{
	u32 v;
	int ret = dchu(dev, cmd, 0, &v);

	if (ret)
		return ret;
	return sysfs_emit(buf, "duty=%u%% temp=%uC raw=0x%08x\n",
			  (v & 0xff) * 100 / 255, (v >> 16) & 0xff, v);
}

static ssize_t fan1_show(struct device *d, struct device_attribute *a, char *b)
{
	return fan_show(d, 0x63, b);
}
static DEVICE_ATTR_RO(fan1);

static ssize_t fan2_show(struct device *d, struct device_attribute *a, char *b)
{
	return fan_show(d, 0x64, b);
}
static DEVICE_ATTR_RO(fan2);

/* Parse a number no larger than max and send it as (prefix | number). */
static ssize_t send(struct device *dev, const char *buf, size_t n,
		    unsigned int base, u32 max, u8 cmd, u32 prefix)
{
	u32 v;
	int ret = kstrtou32(buf, base, &v);

	if (ret)
		return ret;
	if (v > max)
		return -EINVAL;
	ret = dchu(dev, cmd, prefix | v, NULL);
	return ret ? ret : n;
}

static ssize_t profile_store(struct device *d, struct device_attribute *a,
			     const char *b, size_t n)
{
	return send(d, b, n, 10, 3, 0x79, 0x19000000);
}
static DEVICE_ATTR_WO(profile);

static ssize_t kbd_brightness_store(struct device *d, struct device_attribute *a,
				    const char *b, size_t n)
{
	return send(d, b, n, 10, 255, 0x67, 0xF4000000);
}
static DEVICE_ATTR_WO(kbd_brightness);

static ssize_t kbd_color_store(struct device *d, struct device_attribute *a,
			       const char *b, size_t n)
{
	u32 rgb, brg;
	int ret = kstrtou32(b, 16, &rgb);

	if (ret)
		return ret;
	if (rgb > 0xffffff)
		return -EINVAL;
	/* firmware byte order is blue, red, green */
	brg = (rgb & 0xff) << 16 | (rgb & 0xffff00) >> 8;
	ret = dchu(d, 0x67, 0xF0000000 | brg, NULL);
	return ret ? ret : n;
}
static DEVICE_ATTR_WO(kbd_color);

/* Firmware keyboard effects. Values follow the Clevo DCHU command set. */
static const char * const kbd_effect_names[] = {
	"static", "breathe", "cycle", "dance", "flash", "random", "tempo",
	"wave", NULL
};

static const u32 kbd_effect_values[] = {
	0x00000000, 0x1002a000, 0x33010000, 0x80000000,
	0xa0000000, 0x70000000, 0x90000000, 0xb0000000,
};

static ssize_t kbd_effect_store(struct device *d, struct device_attribute *a,
				const char *b, size_t n)
{
	int idx = sysfs_match_string(kbd_effect_names, b);
	int ret;

	if (idx < 0)
		return idx;
	ret = dchu(d, 0x67, kbd_effect_values[idx], NULL);
	return ret ? ret : n;
}
static DEVICE_ATTR_WO(kbd_effect);

static ssize_t kbd_effects_show(struct device *d, struct device_attribute *a,
				char *b)
{
	ssize_t len = 0;
	int i;

	for (i = 0; kbd_effect_names[i]; i++)
		len += sysfs_emit_at(b, len, "%s%s", i ? " " : "",
				     kbd_effect_names[i]);
	return len + sysfs_emit_at(b, len, "\n");
}
static DEVICE_ATTR_RO(kbd_effects);

static ssize_t fan_auto_store(struct device *d, struct device_attribute *a,
			      const char *b, size_t n)
{
	int ret = dchu(d, 0x69, 0x0f, NULL);

	return ret ? ret : n;
}
static DEVICE_ATTR_WO(fan_auto);

static ssize_t fan_max_store(struct device *d, struct device_attribute *a,
			     const char *b, size_t n)
{
	/* Four packed fan bytes: 0xff requests full duty from every fan. */
	int ret = dchu(d, 0x68, 0xffffffff, NULL);

	return ret ? ret : n;
}
static DEVICE_ATTR_WO(fan_max);

static struct attribute *cc60_attrs[] = {
	&dev_attr_fan1.attr, &dev_attr_fan2.attr, &dev_attr_fan_auto.attr,
	&dev_attr_fan_max.attr, &dev_attr_profile.attr,
	&dev_attr_kbd_brightness.attr, &dev_attr_kbd_color.attr,
	&dev_attr_kbd_effect.attr, &dev_attr_kbd_effects.attr, NULL
};
ATTRIBUTE_GROUPS(cc60);

static int cc60_probe(struct platform_device *pdev)
{
	return ACPI_HANDLE(&pdev->dev) ? 0 : -ENODEV;
}

static const struct acpi_device_id cc60_ids[] = { { "CLV0001" }, { } };
MODULE_DEVICE_TABLE(acpi, cc60_ids);

static struct platform_driver cc60_driver = {
	.probe = cc60_probe,
	.driver = {
		.name = "cc60",
		.acpi_match_table = cc60_ids,
		.dev_groups = cc60_groups,
	},
};
module_platform_driver(cc60_driver);
MODULE_DESCRIPTION("Clevo Control Center interface for CLV0001");
MODULE_VERSION("0.2");
MODULE_LICENSE("GPL");
