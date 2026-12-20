// A key=value config file: one pair per line, '#' or ';' starts a comment line, spaces around key
// and value are trimmed. A missing file is just an empty config.
#pragma once

#include <map>
#include <string>

namespace h3lib {

class Config {
public:
    static Config load(const std::string& path);
    static Config parse(const std::string& text);

    bool has(const std::string& key) const { return values_.count(key) != 0; }
    std::string get(const std::string& key, const std::string& def = "") const;
    // atoi of the value if the key is there (so "abc" gives 0), else def.
    int get_int(const std::string& key, int def) const;
    float get_float(const std::string& key, float def) const;
    // 1/true/yes/on and 0/false/no/off; anything else gives def.
    bool get_bool(const std::string& key, bool def) const;

    const std::map<std::string, std::string>& values() const { return values_; }

private:
    std::map<std::string, std::string> values_;
};

}  // namespace h3lib
